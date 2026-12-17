using System.Net.Http.Headers;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// Keeps files in one private Azure Blob container (<c>AzureBlobSettings</c>). The blob name is the storage key. Browsers
/// read a file through a short-lived, read-only SAS URL for that one blob; the connection string must hold the account key.
/// </summary>
public sealed class AzureBlobFileStorage : IFileStorage
{
    /// <summary>Content type by extension: PDF, PNG, JPEG, DOCX, CSV and XLSX are all known.</summary>
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private readonly BlobContainerClient _container;
    private readonly TimeProvider _time;
    private readonly TimeSpan _linkLifetime;

    public AzureBlobFileStorage(IOptions<AzureBlobSettings> options, TimeProvider time)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.BlobConString) || string.IsNullOrWhiteSpace(settings.ContainerId))
        {
            throw new InvalidOperationException(
                $"{AzureBlobSettings.SectionName}:{nameof(settings.BlobConString)} and {nameof(settings.ContainerId)} are required.");
        }

        _container = new BlobContainerClient(settings.BlobConString, settings.ContainerId);
        _time = time;
        _linkLifetime = TimeSpan.FromMinutes(settings.SasMinutes > 0 ? settings.SasMinutes : AzureBlobSettings.DefaultSasMinutes);
    }

    public async Task<Uri?> CreateReadUrlAsync(string key, string fileName, string contentType, CancellationToken cancellationToken, bool download = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var blob = _container.GetBlobClient(key);
        if (!(await blob.ExistsAsync(cancellationToken)).Value)
        {
            throw new FileNotFoundException("No stored file has that key.");
        }

        var shows = !download && contentType is "application/pdf" or "image/png" or "image/jpeg";
        var sas = new BlobSasBuilder(BlobSasPermissions.Read, _time.GetUtcNow().Add(_linkLifetime))
        {
            ContentType = contentType,
            ContentDisposition = new ContentDispositionHeaderValue(shows ? "inline" : "attachment") { FileNameStar = fileName }.ToString(),
        };

        // Azurite in development is plain HTTP; a real account is always HTTPS only.
        if (blob.Uri.Scheme == Uri.UriSchemeHttps)
        {
            sas.Protocol = SasProtocol.Https;
        }

        return blob.GenerateSasUri(sas);
    }

    public async Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var key = StorageKeys.Create(folder, fileName, _time.GetUtcNow());

        // The blob keeps its content type, so it is right in the portal, Storage Explorer and any link to it.
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = ContentTypes.TryGetContentType(key, out var type) ? type : "application/octet-stream" },
            Conditions = new BlobRequestConditions { IfNoneMatch = Azure.ETag.All }, // never overwrite
        };
        await _container.GetBlobClient(key).UploadAsync(content, options, cancellationToken);
        return key;
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        try
        {
            return await _container.GetBlobClient(key).OpenReadAsync(cancellationToken: cancellationToken);
        }
        // Only a missing blob: a missing container or a bad account is a configuration error and must surface as one.
        catch (Azure.RequestFailedException ex) when (ex.ErrorCode == BlobErrorCode.BlobNotFound)
        {
            throw new FileNotFoundException("No stored file has that key.", ex);
        }
    }
}
