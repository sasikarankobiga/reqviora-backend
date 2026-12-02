using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using Reqviora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Application.Features.Authentication.DTOs;
using Reqviora.Domain.Entities;

namespace Reqviora.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public sealed class UsersController(ReqvioraDbContext db, IFileStorageService storage,
    ILogger<UsersController> logger) : ControllerBase
{
    private const int MaxImageBytes = 2 * 1024 * 1024;

    [HttpGet("me")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (!TryUserId(out var id)) return Unauthorized();
        var user = await FindUser(id, cancellationToken);
        return user is null ? NotFound() : Ok(await ProfileAsync(user, cancellationToken));
    }

    public sealed record V10SelfProfileUpdateRequest(
        [property: Required, StringLength(200, MinimumLength = 2)] string DisplayName);

    [HttpPatch("me/profile")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProfile(
        [FromBody] V10SelfProfileUpdateRequest request, CancellationToken cancellationToken)
    {
        if (!TryUserId(out var id)) return Unauthorized();
        var name = request.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length is < 2 or > 200)
            return BadRequest(new ProblemDetails { Title = "Display name must contain between 2 and 200 characters.", Status = 400 });
        var user = await FindUser(id, cancellationToken);
        if (user is null) return NotFound();
        user.DisplayName = name;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        return Ok(await ProfileAsync(user, cancellationToken));
    }

    [HttpPost("me/profile-image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImageBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageBytes + 65536)]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UploadImage(IFormFile file, CancellationToken cancellationToken)
    {
        if (!TryUserId(out var id)) return Unauthorized();
        var user = await FindUser(id, cancellationToken);
        if (user is null) return NotFound();
        if (file is null || file.Length == 0) return BadRequest();
        if (file.Length > MaxImageBytes) return StatusCode(413);
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, cancellationToken);
        var format = Inspect(buffer.ToArray(), file.ContentType);
        if (format is null) return BadRequest(new ProblemDetails { Title = "Invalid or unsupported image.", Status = 400 });
        buffer.Position = 0;
        string path;
        try { path = await storage.SaveAsync(buffer, "avatar" + format.Value.Extension, cancellationToken); }
        catch (InvalidDataException) { return BadRequest(); }
        var previous = user.ProfileImageStoragePath;
        user.ProfileImageStoragePath = path;
        user.ProfileImageMediaType = format.Value.MediaType;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            await CleanupAsync(path);
            return Conflict();
        }
        catch
        {
            db.ChangeTracker.Clear();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var persisted = await db.Users.AsNoTracking().Where(u => u.Id == id)
                    .Select(u => u.ProfileImageStoragePath).SingleOrDefaultAsync(timeout.Token);
                if (persisted != path) await CleanupAsync(path);
            }
            catch { logger.LogWarning("Profile image persistence outcome could not be verified."); }
            throw;
        }
        await CleanupAsync(previous);
        return Ok(await ProfileAsync(user, cancellationToken));
    }

    [HttpGet("me/profile-image")]
    public async Task<IActionResult> GetImage(CancellationToken cancellationToken)
    {
        if (!TryUserId(out var id)) return Unauthorized();
        var user = await FindUser(id, cancellationToken);
        if (user?.ProfileImageStoragePath is not { } path || user.ProfileImageMediaType is not { } mediaType)
            return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        try { return File(await storage.OpenReadAsync(path, cancellationToken), mediaType); }
        catch (FileNotFoundException) { return NotFound(); }
        catch (DirectoryNotFoundException) { return NotFound(); }
    }

    [HttpDelete("me/profile-image")]
    public async Task<IActionResult> RemoveImage(CancellationToken cancellationToken)
    {
        if (!TryUserId(out var id)) return Unauthorized();
        var user = await FindUser(id, cancellationToken);
        if (user is null) return NotFound();
        var previous = user.ProfileImageStoragePath;
        user.ProfileImageStoragePath = null;
        user.ProfileImageMediaType = null;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        await CleanupAsync(previous);
        return NoContent();
    }

    private bool TryUserId(out Guid id) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out id);

    private Task<User?> FindUser(Guid id, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(u => u.Id == id && !u.IsDisabled, ct);

    private async Task<UserProfileDto> ProfileAsync(User user, CancellationToken ct)
    {
        string? url = null;
        if (user.ProfileImageStoragePath is { } path)
        {
            Uri? signed = null;
            try { signed = await storage.CreateSignedReadUrlAsync(path, TimeSpan.FromMinutes(5), ct); }
            catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException)
            { logger.LogWarning("Profile image signed URL unavailable."); }
            url = signed is { IsAbsoluteUri: true, Scheme: "https" } ? signed.AbsoluteUri
                : Url.Action(nameof(GetImage), "Users", null, Request.Scheme);
        }
        Response.Headers.CacheControl = "private, no-store";
        return new UserProfileDto(user.Id, user.Email, user.DisplayName, user.EmailVerified, user.ReferenceId, url);
    }

    private async Task CleanupAsync(string? path)
    {
        if (path is null) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await storage.DeleteAsync(path, timeout.Token); }
        catch (Exception) { logger.LogWarning("Profile image cleanup failed; storage reconciliation required."); }
    }

    private static (string MediaType, string Extension)? Inspect(ReadOnlySpan<byte> bytes, string declared)
    {
        if (bytes.Length < 16 || bytes.Length > MaxImageBytes) return null;
        if (string.Equals(declared, "image/png", StringComparison.OrdinalIgnoreCase)
            && bytes.Length >= 45
            && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && BinaryPrimitives.ReadUInt32BigEndian(bytes[8..12]) == 13
            && bytes[12..16].SequenceEqual("IHDR"u8)
            && BinaryPrimitives.ReadUInt32BigEndian(bytes[16..20]) is > 0 and <= 8192
            && BinaryPrimitives.ReadUInt32BigEndian(bytes[20..24]) is > 0 and <= 8192
            && bytes[^12..].SequenceEqual(new byte[] { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 }))
            return ("image/png", ".png");
        if (string.Equals(declared, "image/jpeg", StringComparison.OrdinalIgnoreCase)
            && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255
            && bytes[^2] == 255 && bytes[^1] == 217)
            return ("image/jpeg", ".jpg");
        if (string.Equals(declared, "image/webp", StringComparison.OrdinalIgnoreCase)
            && bytes.Length >= 24 && bytes[..4].SequenceEqual("RIFF"u8)
            && bytes[8..12].SequenceEqual("WEBP"u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]) == bytes.Length - 8
            && (bytes[12..16].SequenceEqual("VP8 "u8) || bytes[12..16].SequenceEqual("VP8L"u8) || bytes[12..16].SequenceEqual("VP8X"u8)))
            return ("image/webp", ".webp");
        return null;
    }
}
