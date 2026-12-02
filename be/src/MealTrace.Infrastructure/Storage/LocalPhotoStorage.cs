using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MealTrace.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace MealTrace.Infrastructure.Storage;

public sealed record PhotoStorageOptions(string RootPath);

public sealed partial class LocalPhotoStorage(PhotoStorageOptions options, ILogger<LocalPhotoStorage> logger) : IPhotoStorage
{
    private readonly string _rootPath = Path.GetFullPath(options.RootPath);

    public async Task<string> WriteAtomicVerifiedAsync(string objectKey, byte[] content, string expectedSha256, CancellationToken ct = default)
    {
        var targetPath = ResolvePath(objectKey);
        var normalizedExpected = expectedSha256.Trim().ToLowerInvariant();
        var directory = Path.GetDirectoryName(targetPath)!;
        Directory.CreateDirectory(directory);

        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await fs.WriteAsync(content, ct);
                await fs.FlushAsync(ct);
                fs.Flush(flushToDisk: true);
            }

            byte[] readBackHash;
            await using (var verifyStream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            {
                readBackHash = await SHA256.HashDataAsync(verifyStream, ct);
            }

            var actualSha256 = Convert.ToHexString(readBackHash).ToLowerInvariant();
            if (!string.Equals(actualSha256, normalizedExpected, StringComparison.Ordinal))
            {
                throw new IOException($"Photo checksum mismatch after disk flush for '{objectKey}'.");
            }

            File.Move(tempPath, targetPath, overwrite: true);
            return actualSha256;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Atomic photo write failed for {ObjectKey}", objectKey);
            throw;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException cleanupEx)
                {
                    logger.LogWarning(cleanupEx, "Failed to clean up temp photo file {TempPath}", tempPath);
                }
            }
        }
    }

    public Task<bool> ExistsAsync(string objectKey, CancellationToken ct = default)
    {
        var path = ResolvePath(objectKey);
        return Task.FromResult(File.Exists(path));
    }

    public async Task<byte[]?> ReadBytesAsync(string objectKey, CancellationToken ct = default)
    {
        var path = ResolvePath(objectKey);
        if (!File.Exists(path))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(path, ct);
    }

    public Task DeleteIfExistsAsync(string objectKey, CancellationToken ct = default)
    {
        var path = ResolvePath(objectKey);
        if (File.Exists(path))
        {
            File.Delete(path);
            logger.LogInformation("Deleted photo object {ObjectKey}", objectKey);
        }

        return Task.CompletedTask;
    }

    public Task<int> CleanupOrphanTempFilesAsync(TimeSpan olderThan, CancellationToken ct = default)
    {
        if (!Directory.Exists(_rootPath))
        {
            return Task.FromResult(0);
        }

        var cutoff = DateTime.UtcNow - olderThan;
        var deleted = 0;

        foreach (var file in Directory.EnumerateFiles(_rootPath, "*.tmp", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (File.GetLastWriteTimeUtc(file) <= cutoff)
                {
                    File.Delete(file);
                    deleted++;
                }
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Failed to remove orphan temp photo file {File}", file);
            }
        }

        if (deleted > 0)
        {
            logger.LogInformation("Cleaned up {Count} orphan temp photo files", deleted);
        }

        return Task.FromResult(deleted);
    }

    private string ResolvePath(string objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey) || !ObjectKeyPattern().IsMatch(objectKey))
        {
            throw new ArgumentException("Invalid photo object key.", nameof(objectKey));
        }

        var relative = objectKey.Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, relative));
        var rootWithSep = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!fullPath.StartsWith(rootWithSep, comparison))
        {
            throw new ArgumentException("Photo object key escapes storage root.", nameof(objectKey));
        }

        return fullPath;
    }

    [GeneratedRegex("^[0-9a-f]{32}/[0-9a-f]{32}\\.(jpg|png)$", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectKeyPattern();
}
