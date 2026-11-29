namespace Reqviora.Infrastructure.Services;

internal static class StorageUploadBuffer
{
    public static async Task<MemoryStream> ReadAsync(Stream source, long limit, CancellationToken cancellationToken)
    {
        const string invalidSize = "File is empty or exceeds the configured size limit.";
        if (limit <= 0)
            throw new InvalidDataException(invalidSize);

        var buffer = new MemoryStream();
        var chunk = new byte[(int)Math.Min(limit, 81920)];
        try
        {
            while (true)
            {
                var remaining = limit - buffer.Length;
                var count = remaining >= chunk.Length ? chunk.Length : (int)remaining + 1;
                var read = await source.ReadAsync(chunk.AsMemory(0, count), cancellationToken);
                if (read == 0)
                    break;
                if (read > remaining)
                    throw new InvalidDataException(invalidSize);
                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0)
                throw new InvalidDataException(invalidSize);
            buffer.Position = 0;
            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }
}
