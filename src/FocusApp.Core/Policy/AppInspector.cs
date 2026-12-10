using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FocusApp.Core.Policy;

public static class AppInspector
{
    [SupportedOSPlatform("windows")]
    public static AppFingerprint Read(string? path)
    {
        var fingerprint = new AppFingerprint
        {
            ImagePath = path,
            FileName = string.IsNullOrWhiteSpace(path) ? null : Path.GetFileName(path),
        };
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return fingerprint;
        }

        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            fingerprint = fingerprint with
            {
                OriginalFileName = info.OriginalFilename,
                ProductName = info.ProductName,
            };
        }
        catch
        {
            // No version resource. The file name and path still match.
        }

        try
        {
#pragma warning disable SYSLIB0057
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            fingerprint = fingerprint with { Publisher = certificate.Subject };
        }
        catch
        {
            // Unsigned programs have no publisher.
        }

        return fingerprint;
    }

    public static AppFingerprint WithHash(AppFingerprint fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint.ImagePath) || !File.Exists(fingerprint.ImagePath))
        {
            return fingerprint;
        }

        try
        {
            using var stream = File.OpenRead(fingerprint.ImagePath);
            var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            return fingerprint with { Sha256 = hash };
        }
        catch
        {
            return fingerprint;
        }
    }
}
