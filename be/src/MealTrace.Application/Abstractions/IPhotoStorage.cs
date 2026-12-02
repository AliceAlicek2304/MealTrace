namespace MealTrace.Application.Abstractions;

public interface IPhotoStorage
{
    Task<string> WriteAtomicVerifiedAsync(string objectKey, byte[] content, string expectedSha256, CancellationToken ct = default);
    Task<bool> ExistsAsync(string objectKey, CancellationToken ct = default);
    Task<byte[]?> ReadBytesAsync(string objectKey, CancellationToken ct = default);
    Task DeleteIfExistsAsync(string objectKey, CancellationToken ct = default);
    Task<int> CleanupOrphanTempFilesAsync(TimeSpan olderThan, CancellationToken ct = default);
}
