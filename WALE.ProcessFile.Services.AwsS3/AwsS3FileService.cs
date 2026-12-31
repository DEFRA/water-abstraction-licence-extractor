using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Services.AwsS3;

public class AwsS3FileService(
    string regionName,
    string ingressBucketName,
    string assetsBucketName,
    string licenceFinderBucketName,
    string? accessKey,
    string? secretKey,
    string? sessionToken) : IFileService
{
    public string IngressFolderPath { get; set; } = ingressBucketName;
    public string AssetsFolderPath { get; set; } = assetsBucketName;
    
    public string LicenceFinderFolderPath { get; set; } = licenceFinderBucketName;
    
    public async Task<List<string>> GetAllFilesAsync()
    {
        // TODO use an approach of reading a file with a list of filenames in it instead
        
        var client = GetS3Client();
        var response = await client.ListObjectsV2Async(
            new ListObjectsV2Request
            {
                BucketName = IngressFolderPath
            });


        if (response.KeyCount == 0)
        {
            return [];
        }
        
        var returnList = (response.S3Objects ?? [])
            .Select(s3Object => s3Object.Key)
            .ToList();

        while (!string.IsNullOrEmpty(response.NextContinuationToken))
        {
            response = await client.ListObjectsV2Async(
                new ListObjectsV2Request
                {
                    ContinuationToken = response.NextContinuationToken,
                    BucketName = IngressFolderPath
                });
            
            returnList.AddRange((response.S3Objects ?? [])
                .Select(s3Object => s3Object.Key));
        }

        return returnList
            .OrderBy(filename => filename)
            .ToList();
    }

    public async Task<List<string>> GetFileNamesWithPrefixAsync(string prefix, StorageFolder folder)
    {
        var client = GetS3Client();
        var keys = new List<string>();
        string? continuationToken = null;

        do
        {
            var response = await client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = folder == StorageFolder.Ingress ? IngressFolderPath : AssetsFolderPath,
                Prefix = prefix,
                ContinuationToken = continuationToken
            });

            keys.AddRange((response.S3Objects ?? []).Select(s3Object => s3Object.Key));
            continuationToken = response.IsTruncated == true ? response.NextContinuationToken : null;
        }
        while (continuationToken != null);

        return keys;
    }

    public async Task<List<FileMetadata>> GetAllFilesWithMetadataAsync(string startAfter, int take)
    {
        var client = GetS3Client();
        var response = !string.IsNullOrEmpty(startAfter)
            ? await client.ListObjectsV2Async(
                new ListObjectsV2Request
                {
                    BucketName = IngressFolderPath,
                    StartAfter = startAfter,
                    MaxKeys = take
                })
            : await client.ListObjectsV2Async(
                new ListObjectsV2Request
                {
                    BucketName = IngressFolderPath,
                    MaxKeys = take
                });

        if (response.KeyCount == 0)
        {
            return [];
        }
        
        var returnList = (response.S3Objects ?? [])
            .Select(s3Object => new FileMetadata
            {
               Filename = s3Object.Key,
               Filesize = s3Object.Size!.Value,
               ModifiedTime = s3Object.LastModified ?? DateTime.MinValue,
            })
            .ToList();

        if (returnList.Count == take)
        {
            return returnList
                .OrderBy(fm => fm.Filename)
                .ToList();
        }
        
        while (!string.IsNullOrEmpty(response.NextContinuationToken))
        {
            response = await client.ListObjectsV2Async(
                new ListObjectsV2Request
                {
                    ContinuationToken = response.NextContinuationToken,
                    BucketName = IngressFolderPath
                });
            
            returnList.AddRange((response.S3Objects ?? [])
                .Select(s3Object => new FileMetadata
                {
                    Filename = s3Object.Key,
                    Filesize = s3Object.Size!.Value,
                    ModifiedTime = s3Object.LastModified ?? DateTime.MinValue
                }));
        }

        return returnList
            .OrderBy(fm => fm.Filename)
            .ToList();
    }

    public async Task<byte[]> GetFileAsBytesAsync(string filename, int chunkIndex, int chunkSize)
    {
        var client = GetS3Client();
        var start = (long)chunkIndex * chunkSize;

        try
        {
            var response = await client.GetObjectAsync(
                new GetObjectRequest
                {
                    BucketName = IngressFolderPath,
                    Key = filename,
                    ByteRange = new ByteRange(start, start + chunkSize - 1)
                });

            using var chunk = new MemoryStream();
            await response.ResponseStream.CopyToAsync(chunk);

            return chunk.ToArray();
        }
        catch (AmazonS3Exception exception)
            when (exception.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable
                || exception.ErrorCode == "InvalidRange")
        {
            // The caller reads until a chunk comes back short, so a file whose length is an exact
            // multiple of the chunk size ends by asking for a range past the end.
            return [];
        }
    }
    
    public async Task<(Stream? Stream, Exception? Exception)> GetFileAsStreamAsync(string filename, bool readIntoMemory)
    {
        var client = GetS3Client();

        try
        {
            var file = await client.GetObjectAsync(
                new GetObjectRequest
                {
                    BucketName = IngressFolderPath,
                    Key = filename
                });

            if (!readIntoMemory)
            {
                return (file.ResponseStream, null);
            }

            var memoryStream = new MemoryStream();
            await file.ResponseStream.CopyToAsync(memoryStream);
            
            memoryStream.Position = 0;
            return (memoryStream, null);
        }
        catch (AmazonS3Exception exception)
            when (exception.StatusCode == HttpStatusCode.NotFound
                || exception.ErrorCode == "NoSuchKey")
        {
            // The work list is built from licence_finder_result without checking the bucket, so a
            // row can name a file that is not there.
            return (null, exception);
        }
    }

    public Task UploadFileAsStreamAsync(string filename, Stream stream, string contentType, StorageFolder folder)
    {
        var client = GetS3Client();

        var bucketName = folder switch
        {
            StorageFolder.Ingress => IngressFolderPath,
            StorageFolder.Assets => AssetsFolderPath,
            StorageFolder.LicenceFinder => LicenceFinderFolderPath,
            _ => IngressFolderPath
        };

        return client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = bucketName,
            Key = filename,
            InputStream = stream,
            ContentType = contentType
        }, CancellationToken.None);
    }

    public async Task<string?> UploadFileChunkAsync(
        string filename,
        Stream stream,
        int chunkIndex,
        int totalChunks,
        string? uploadId = null)
    {
        var client = GetS3Client();

        if (chunkIndex == 0)
        {
            var initiateResponse = await client.InitiateMultipartUploadAsync(
                new InitiateMultipartUploadRequest
                {
                    BucketName = IngressFolderPath,
                    Key = filename,
                    ContentType = "application/pdf"
                });
            
            uploadId = initiateResponse.UploadId;
        }

        if (string.IsNullOrEmpty(uploadId))
        {
            throw new InvalidOperationException($"No multipart upload in progress for file {filename}");
        }

        await client.UploadPartAsync(
            new UploadPartRequest
            {
                BucketName = IngressFolderPath,
                Key = filename,
                UploadId = uploadId,
                PartNumber = chunkIndex + 1,
                InputStream = stream,
                PartSize = stream.Length
            });

        if (chunkIndex != totalChunks - 1)
        {
            return uploadId;
        }
        
        var parts = await client.ListPartsAsync(new ListPartsRequest
        {
            BucketName = IngressFolderPath,
            Key = filename,
            UploadId = uploadId
        });

        await client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
        {
            BucketName = IngressFolderPath,
            Key = filename,
            UploadId = uploadId,
            PartETags = parts.Parts.Select(p => new PartETag(p.PartNumber!.Value, p.ETag)).ToList()
        });

        return uploadId;
    }
    
    public Task DeleteAsync(string filename)
    {
        var client = GetS3Client();
        
        return client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = IngressFolderPath,
            Key = filename
        });
    }

    public async Task<bool> ExistsAsync(string filename, StorageFolder folder)
    {
        try
        {
            var client = GetS3Client();
            
            var file = await client.GetObjectAsync(
                new GetObjectRequest
                {
                    BucketName = folder == StorageFolder.Ingress ? IngressFolderPath : AssetsFolderPath,
                    Key = filename
                });

            return file != null;
        }
        catch (AmazonS3Exception ex)
        {
            if (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return false;
            }

            throw;
        }
    }

    public async Task RenameAsync(string originalFilename, string newFilename)
    {
        var client = GetS3Client();
        
        await client.CopyObjectAsync(
            new CopyObjectRequest
            {
                SourceBucket = IngressFolderPath,
                SourceKey = originalFilename,
                DestinationBucket = IngressFolderPath,
                DestinationKey = newFilename
            });
        
        await client.DeleteObjectAsync(
            new DeleteObjectRequest
            {
                BucketName = IngressFolderPath,
                Key = originalFilename
            });
    }

    public async Task CopyAsync(string filename, string destinationBucketName)
    {
        var client = GetS3Client();
        
        await client.CopyObjectAsync(
            new CopyObjectRequest
            {
                SourceBucket = IngressFolderPath,
                SourceKey = filename,
                DestinationBucket = destinationBucketName,
                DestinationKey = filename
            });
    }
    
    public Task<string> GetPresignedUrlAsync(string filename, StorageFolder folder)
    {
        var request = new GetPreSignedUrlRequest
        {
            BucketName = folder == StorageFolder.Ingress ? IngressFolderPath : AssetsFolderPath,
            Key = filename,
            Expires = DateTime.Now.AddMinutes(60),
            Protocol = Protocol.HTTPS
        };

        return GetS3Client().GetPreSignedURLAsync(request);
    }

    public string GetHttpsUrl(string filename, StorageFolder folder)
    {
        var bucketName = folder == StorageFolder.Ingress ? IngressFolderPath : AssetsFolderPath;

        // Escaped per path segment, not whole: Uri.EscapeDataString would encode any "/" in a key
        // as %2F and address a different object. Keys here are flat today, but that is not
        // enforced anywhere.
        var key = string.Join('/', filename.Split('/').Select(Uri.EscapeDataString));

        return $"https://{bucketName}.s3.{regionName}.amazonaws.com/{key}";
    }

    private AmazonS3Client GetS3Client()
    {
        if (_client != null)
        {
            return _client;
        }
        
        var s3Config = new AmazonS3Config
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(regionName)
        };
        
        AmazonS3Client client;

        if (!string.IsNullOrEmpty(accessKey))
        {
            if (!string.IsNullOrEmpty(sessionToken))
            {
                client = new AmazonS3Client(
                    new SessionAWSCredentials(accessKey, secretKey, sessionToken),
                    s3Config);                
            }
            else
            {
                client = new AmazonS3Client(
                    new BasicAWSCredentials(accessKey, secretKey),
                    s3Config);
            }
        }
        else
        {
            client = new AmazonS3Client(s3Config);
        }
        
        _client = client;
        return client;
    }

    private AmazonS3Client? _client;
}