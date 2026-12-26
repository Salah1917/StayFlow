using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Media.Services;

public sealed class MediaMinioOptions
{
    public const string SectionName = "Minio";

    public string Endpoint { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public bool UseSsl { get; set; }

    public string BucketName { get; set; } = "stayflow-media";
}

public interface IObjectStorage
{
    Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default);

    Task PutAsync(
        string objectKey,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<string> CreateReadUrlAsync(
        string objectKey,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default);
}

public sealed class InMemoryObjectStorage(IClock clock) : IObjectStorage
{
    private readonly ConcurrentDictionary<string, (byte[] Content, string ContentType)> _objects = new();
    private long _token;

    public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(_objects.ContainsKey(objectKey));

    public Task PutAsync(
        string objectKey,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        _objects[objectKey] = (content.ToArray(), contentType);
        return Task.CompletedTask;
    }

    public Task<string> CreateReadUrlAsync(
        string objectKey,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        if (!_objects.ContainsKey(objectKey))
        {
            throw new KeyNotFoundException($"Object '{objectKey}' was not found.");
        }

        var expiresAt = clock.UtcNow.Add(ttl);
        var token = Interlocked.Increment(ref _token);
        var url = $"https://storage.local/read/{Uri.EscapeDataString(objectKey)}?token={token}&expires={expiresAt.ToUnixTimeSeconds()}";
        return Task.FromResult(url);
    }

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        _objects.TryRemove(objectKey, out _);
        return Task.CompletedTask;
    }
}

public sealed class MinioObjectStorage : IObjectStorage
{
    private readonly IMinioClient _client;
    private readonly string _bucketName;
    private volatile bool _bucketEnsured;

    public MinioObjectStorage(IMinioClient client, IOptions<MediaMinioOptions> options)
    {
        _client = client;
        _bucketName = string.IsNullOrWhiteSpace(options.Value.BucketName)
            ? "stayflow-media"
            : options.Value.BucketName;
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        try
        {
            await _client.StatObjectAsync(
                new StatObjectArgs().WithBucket(_bucketName).WithObject(objectKey),
                cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task PutAsync(
        string objectKey,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        await EnsureBucketAsync(cancellationToken);

        await using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(
            new PutObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectKey)
                .WithStreamData(stream)
                .WithObjectSize(content.Length)
                .WithContentType(contentType),
            cancellationToken);
    }

    public async Task<string> CreateReadUrlAsync(
        string objectKey,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        var expirySeconds = Math.Clamp((int)Math.Ceiling(ttl.TotalSeconds), 60, 604800);
        return await _client.PresignedGetObjectAsync(
            new PresignedGetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectKey)
                .WithExpiry(expirySeconds));
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        await _client.RemoveObjectAsync(
            new RemoveObjectArgs().WithBucket(_bucketName).WithObject(objectKey),
            cancellationToken);
    }

    private async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        if (_bucketEnsured)
        {
            return;
        }

        var exists = await _client.BucketExistsAsync(
            new BucketExistsArgs().WithBucket(_bucketName),
            cancellationToken);

        if (!exists)
        {
            await _client.MakeBucketAsync(
                new MakeBucketArgs().WithBucket(_bucketName),
                cancellationToken);
        }

        _bucketEnsured = true;
    }
}
