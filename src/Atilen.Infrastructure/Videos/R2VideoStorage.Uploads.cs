using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using Atilen.Application.Abstractions.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class R2VideoStorage
{
    // La clave de la subida es «clave final|id de la subida por partes de R2».
    public async Task<string> BeginUploadAsync(VideoObjectName name, string contentType, CancellationToken cancellationToken)
    {
        var key = NewKey(name);
        var response = await _client.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest
        {
            BucketName = Bucket,
            Key = key,
            ContentType = contentType,
        }, cancellationToken);
        return $"{key}|{response.UploadId}";
    }

    // El trozo se lee entero antes de mandarlo (como mucho Videos:ChunkSizeMb): si la petición del navegador se corta a
    // medias no llega nada a R2. Reenviar el mismo trozo sustituye la parte: los reintentos nunca corrompen el archivo.
    [SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms",
        Justification = "El MD5 es el Content-MD5 que pide el protocolo de S3/R2 para comprobar la integridad de cada trozo, no seguridad.")]
    public async Task<long> AppendUploadAsync(string uploadKey, int chunkIndex, Stream chunk, long offset, long length, CancellationToken cancellationToken)
    {
        var (key, uploadId) = UploadOf(uploadKey);
        if (length <= 0 || length > int.MaxValue) return 0;

        var buffer = ArrayPool<byte>.Shared.Rent((int)length);
        try
        {
            var read = await chunk.ReadAtLeastAsync(buffer.AsMemory(0, (int)length), (int)length, throwOnEndOfStream: false, cancellationToken);
            // Más bytes de los anunciados: el trozo no es el que se esperaba.
            if (read != length || await chunk.ReadAsync(new byte[1], cancellationToken) > 0) return 0;

            await using var part = new MemoryStream(buffer, 0, (int)length, writable: false);
            await _client.UploadPartAsync(new UploadPartRequest
            {
                BucketName = Bucket,
                Key = key,
                UploadId = uploadId,
                PartNumber = chunkIndex + 1,
                PartSize = length,
                InputStream = part,
                MD5Digest = Convert.ToBase64String(MD5.HashData(buffer.AsSpan(0, (int)length))),
                DisablePayloadSigning = _https,
            }, cancellationToken);
            return length;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public async Task<string> CommitUploadAsync(string uploadKey, long expectedBytes, CancellationToken cancellationToken)
    {
        var (key, uploadId) = UploadOf(uploadKey);

        var parts = new List<PartETag>();
        int? marker = null;
        while (true)
        {
            var page = await _client.ListPartsAsync(new ListPartsRequest
            {
                BucketName = Bucket,
                Key = key,
                UploadId = uploadId,
                PartNumberMarker = marker?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }, cancellationToken);
            parts.AddRange((page.Parts ?? []).Select(p => new PartETag(p.PartNumber ?? 0, p.ETag)));
            if (page.IsTruncated != true || page.NextPartNumberMarker is null) break;
            marker = page.NextPartNumberMarker;
        }

        await _client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
        {
            BucketName = Bucket,
            Key = key,
            UploadId = uploadId,
            PartETags = parts.OrderBy(p => p.PartNumber).ToList(),
        }, cancellationToken);

        var metadata = await _client.GetObjectMetadataAsync(Bucket, key, cancellationToken);
        if (metadata.ContentLength != expectedBytes)
        {
            await DeleteAsync(key, CancellationToken.None);
            throw new InvalidOperationException($"La subida mide {metadata.ContentLength} bytes y se esperaban {expectedBytes}.");
        }
        return key;
    }

    public async Task DiscardUploadAsync(string uploadKey, CancellationToken cancellationToken)
    {
        var (key, uploadId) = UploadOf(uploadKey);
        try
        {
            await _client.AbortMultipartUploadAsync(Bucket, key, uploadId, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Ya no estaba (se completó o la borró la regla de caducidad del bucket).
        }
    }

    private (string Key, string UploadId) UploadOf(string uploadKey)
    {
        var separator = uploadKey.IndexOf('|');
        if (separator <= 0 || separator == uploadKey.Length - 1)
            throw new InvalidOperationException("Clave de subida no válida.");
        return (Checked(uploadKey[..separator]), uploadKey[(separator + 1)..]);
    }
}
