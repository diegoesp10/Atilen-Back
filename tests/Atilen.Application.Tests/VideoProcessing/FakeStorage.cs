using Atilen.Application.Abstractions.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

internal sealed class FakeStorage : IVideoStorage
{
    public readonly List<string> Deleted = [];

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        Deleted.Add(storageKey);
        return Task.CompletedTask;
    }

    public readonly List<VideoObjectName> Published = [];
    public int CopiesTaken;
    public int CopiesReleased;
    public Uri? Link;
    public Action? OnPublish;

    public Task<Uri?> ProcessingLinkAsync(string storageKey, TimeSpan lifetime, CancellationToken cancellationToken) => Task.FromResult(Link);

    public VideoStorageInfo Info => new("disk", "pruebas", false);
    public Task<string> SaveAsync(Stream content, long length, VideoObjectName name, string contentType, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<string> BeginUploadAsync(VideoObjectName name, string contentType, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<long> AppendUploadAsync(string uploadKey, int chunkIndex, Stream chunk, long offset, long length, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<string> CommitUploadAsync(string uploadKey, long expectedBytes, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task DiscardUploadAsync(string uploadKey, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<Uri?> DirectLinkAsync(string storageKey, VideoLink link, CancellationToken cancellationToken) => Task.FromResult<Uri?>(null);

    public Task<VideoLocalCopy> LocalCopyAsync(string storageKey, CancellationToken cancellationToken)
    {
        CopiesTaken++;
        return Task.FromResult(new VideoLocalCopy($"local/{storageKey}", () =>
        {
            CopiesReleased++;
            return ValueTask.CompletedTask;
        }));
    }

    public string NewWorkFile(string extension) => $"work{extension}";

    public readonly List<string> WorkDiscarded = [];

    public void DiscardWorkFile(string workFile) => WorkDiscarded.Add(workFile);

    public Task<string> PublishAsync(string workFile, VideoObjectName name, string contentType, CancellationToken cancellationToken)
    {
        OnPublish?.Invoke();
        Published.Add(name);
        return Task.FromResult("new.mp4");
    }

    public int CleanWork() => 0;

    public async IAsyncEnumerable<StoredVideoObject> ListAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }
}
