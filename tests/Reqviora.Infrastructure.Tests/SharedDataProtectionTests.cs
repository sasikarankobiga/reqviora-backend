using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class SharedDataProtectionTests
{
    [Fact]
    public void Independent_instances_open_packages_with_a_shared_certificate_protected_ring()
    {
        var ring = Directory.CreateTempSubdirectory("reqviora-dp-test-");
        try
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=REQVIORA disposable test fixture", rsa,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
            IDataProtector Protector(string instance) => DataProtectionProvider.Create(ring,
                builder => builder.SetApplicationName(instance).ProtectKeysWithCertificate(certificate))
                .CreateProtector("privacy-fixture");
            var package = Protector("reqviora").Protect("private fixture");
            Assert.Equal("private fixture", Protector("reqviora").Unprotect(package));
            Assert.ThrowsAny<CryptographicException>(() => Protector("unrelated-deployment").Unprotect(package));
            var keyFile = Assert.Single(ring.GetFiles("key-*.xml"));
            Assert.Contains("encryptedSecret", File.ReadAllText(keyFile.FullName));
        }
        finally { ring.Delete(recursive: true); }
    }
}
