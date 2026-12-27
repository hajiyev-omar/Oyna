namespace Common.Files;

/// <summary>
/// Private file storage. Files leave it only through an endpoint that has checked the caller's rights; nothing is served
/// by the storage itself.
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken);

    /// <summary>For a file that is too large for the memory. The stream can seek and stays open.</summary>
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>Null when there is no such file. The caller disposes the stream.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Does nothing when there is no such file.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
