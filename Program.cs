using Amazon.Runtime;
using Amazon.Runtime.Internal;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using System.Text;

namespace S3CLI
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            string url = "";
            string bucket = "";
            string key = "";
            string secret = "";
            string filepath = "";
            string s3path = "";
            string output = "";
            bool download = false;

            int counter = 0;
            foreach (var arg in args)
            {
                switch (arg.ToUpper())
                {
                    case "-URL":
                        url = args[counter + 1];
                        break;
                    case "-BUCKET":
                        bucket = args[counter + 1];
                        break;
                    case "-KEY":
                        key = args[counter + 1];
                        break;
                    case "-SECRET":
                        secret = args[counter + 1];
                        break;
                    case "-FILE":
                        filepath = args[counter + 1];
                        break;
                    case "-S3PATH":
                        s3path = args[counter + 1];
                        break;
                    case "-OUTPUT":
                        output = args[counter + 1];
                        break;
                    case "-DOWNLOAD":
                        download = true;
                        break;
                    case "-HELP":
                        Console.Write(generateHelpOutput());
                        return;
                    default:
                        break;
                }
                counter++;
            }

            if (!url.Contains("https://"))
            {
                Console.WriteLine("URL must include https://");
                url = "";
            }

            if (download)
            {
                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(output))
                {
                    Console.WriteLine("Not all parameters were provided. Required: -url, -output\nUse -help for usage");
                    return;
                }

                try
                {
                    await DownloadFileFromUrl(url, output, key, secret);
                }
                catch (Exception e)
                {
                    Console.WriteLine($"{e.Message}");
                }
                return;
            }

            if (!string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(bucket) && !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(secret))
            {
                if (string.IsNullOrEmpty(s3path))
                {
                    s3path = "/";
                }

                try
                {
                    await UploadFileToS3(filepath, url, bucket, key, secret, s3path);
                }
                catch (Exception e)
                {
                    Console.WriteLine($"{e.Message}");
                }

            }
            else
            {
                Console.WriteLine("Not all parameters were provided. Required: -url, -bucket, -key, -secret, -file\nUse -help for usage");
            }
        }

        private static string ToS3Path(string NTFSPath)
        {
            return NTFSPath.Replace("\\", "/").Replace("//", "/");
        }

        private static async Task UploadFileToS3(string filePath, string s3Host, string s3BucketName, string s3AccessKey, string s3SecureKey, string s3Path = "/")
        {
            var config = new AmazonS3Config { ServiceURL = s3Host };
            var s3Credentials = new BasicAWSCredentials(s3AccessKey, s3SecureKey);
            AmazonS3Client s3Client = new AmazonS3Client(s3Credentials, config);
            using var s3TransferUtil = new TransferUtility(s3Client);

            var fileInfo = new FileInfo(filePath);
            var totalBytes = fileInfo.Length;
            var fileName = Path.GetFileName(filePath);

            Console.WriteLine($"Starting upload: {fileName} ({FormatBytes(totalBytes)})");

            var request = new TransferUtilityUploadRequest
            {
                BucketName = s3BucketName,
                Key = ToS3Path(string.Concat(s3Path, "/", Path.GetFileName(filePath))),
                FilePath = filePath
            };


            #region Set up progress tracking

            var lastUpdate = DateTime.Now;
            var startTime = DateTime.Now;

            request.UploadProgressEvent+= (sender, args) =>
            {
                var now = DateTime.Now;

                //Prevent excessive updates on screen
                if ((now - lastUpdate).TotalMilliseconds < 100) return;


                lastUpdate = now;

                var percentComplete = (double)args.TransferredBytes / totalBytes * 100;
                var elapsed = now - startTime;
                var speed = args.TransferredBytes / elapsed.TotalSeconds;
                var eta = TimeSpan.FromSeconds((totalBytes - args.TransferredBytes) / speed);

                var progressWidth = 30;
                var progress = (int)(percentComplete / 100 * progressWidth);
                var progressBar = new string('█', progress) + new string('░', progressWidth - progress);

                Console.Write($"\r[{progressBar}] {percentComplete:F1}% " +
                             $"{FormatBytes(args.TransferredBytes)}/{FormatBytes(totalBytes)} " +
                             $"({FormatBytes((long)speed)}/s, ETA: {eta:mm\\:ss})");
            };


            #endregion

            try
            {
                await s3TransferUtil.UploadAsync(request);

                var progressWidth = 30;
                var progress = (int)(100 / 100 * progressWidth);
                var progressBar = new string('█', progress) + new string('░', progressWidth - progress);

                Console.Write($"\r[{progressBar}] {100:F1}% " +
                             $"{FormatBytes(totalBytes)}/{FormatBytes(totalBytes)} " +
                             $"({FormatBytes((long)0)}/s, ETA: {0:mm\\:ss})");

                Console.WriteLine($"\nUploaded File: {fileName} ({FormatBytes(totalBytes)})");
            }
            catch (Exception putException)
            {
                throw new Exception($"Upload Failed {filePath} ({putException.Message})");
            }

        }

        private static async Task DownloadFileFromUrl(string fileUrl, string outputPath, string accessKey, string secureKey)
        {
            var targetFile = Path.GetFullPath(outputPath);
            var targetDir = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrEmpty(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            var fileName = Path.GetFileName(targetFile);

            var startTime = DateTime.Now;
            var lastUpdate = DateTime.Now;
            long totalBytes = 0;
            long receivedBytes = 0;

            var progress = new Progress<long>(bytes =>
            {
                receivedBytes = bytes;
                var now = DateTime.Now;

                //Prevent excessive updates on screen
                if ((now - lastUpdate).TotalMilliseconds < 100) return;
                lastUpdate = now;

                var elapsed = now - startTime;
                var speed = bytes / Math.Max(elapsed.TotalSeconds, 0.001);

                if (totalBytes > 0)
                {
                    var percentComplete = (double)bytes / totalBytes * 100;
                    var eta = TimeSpan.FromSeconds((totalBytes - bytes) / Math.Max(speed, 0.001));

                    var progressWidth = 30;
                    var filled = (int)(percentComplete / 100 * progressWidth);
                    var progressBar = new string('█', filled) + new string('░', progressWidth - filled);

                    Console.Write($"\r[{progressBar}] {percentComplete:F1}% " +
                                  $"{FormatBytes(bytes)}/{FormatBytes(totalBytes)} " +
                                  $"({FormatBytes((long)speed)}/s, ETA: {eta:mm\\:ss})");
                }
                else
                {
                    Console.Write($"\r{FormatBytes(bytes)} ({FormatBytes((long)speed)}/s)");
                }
            });

            try
            {
                if (!string.IsNullOrEmpty(accessKey) && !string.IsNullOrEmpty(secureKey))
                {
                    // Authenticated download of a private object via the AWS SDK.
                    // The endpoint is the S3 service root; bucket and key are
                    // derived from the URL path (first segment = bucket).
                    var uri = new Uri(fileUrl);
                    var path = uri.AbsolutePath.TrimStart('/');
                    var slash = path.IndexOf('/');
                    if (slash < 0)
                    {
                        throw new Exception($"Cannot derive bucket/object key from URL: {fileUrl}");
                    }

                    var bucketName = path.Substring(0, slash);
                    var objectKey = Uri.UnescapeDataString(path.Substring(slash + 1));
                    var serviceUrl = $"{uri.Scheme}://{uri.Authority}";

                    var config = new AmazonS3Config { ServiceURL = serviceUrl };
                    var credentials = new BasicAWSCredentials(accessKey, secureKey);
                    using var s3Client = new AmazonS3Client(credentials, config);

                    var meta = await s3Client.GetObjectMetadataAsync(bucketName, objectKey);
                    totalBytes = meta.ContentLength;
                    Console.WriteLine($"Starting download: {fileName} ({FormatBytes(totalBytes)})");

                    var getRequest = new GetObjectRequest { BucketName = bucketName, Key = objectKey };
                    using var response = await s3Client.GetObjectAsync(getRequest);
                    await CopyStreamWithProgress(response.ResponseStream, targetFile, totalBytes, progress);
                }
                else
                {
                    // Public or presigned URL via a plain HTTPS GET.
                    using var httpClient = new HttpClient();
                    using var response = await httpClient.GetAsync(fileUrl, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode();

                    totalBytes = response.Content.Headers.ContentLength ?? 0;
                    Console.WriteLine(totalBytes > 0
                        ? $"Starting download: {fileName} ({FormatBytes(totalBytes)})"
                        : $"Starting download: {fileName}");

                    using var contentStream = await response.Content.ReadAsStreamAsync();
                    await CopyStreamWithProgress(contentStream, targetFile, totalBytes, progress);
                }

                if (totalBytes > 0)
                {
                    var progressWidth = 30;
                    var progressBar = new string('█', progressWidth);
                    Console.Write($"\r[{progressBar}] {100:F1}% " +
                                  $"{FormatBytes(totalBytes)}/{FormatBytes(totalBytes)} " +
                                  $"({FormatBytes((long)0)}/s, ETA: 00:00)");
                }

                Console.WriteLine($"\nDownloaded File: {fileName} ({FormatBytes(receivedBytes)}) -> {targetFile}");
            }
            catch (Exception downloadException)
            {
                throw new Exception($"Download Failed {fileUrl} ({downloadException.Message})");
            }
        }

        private static async Task CopyStreamWithProgress(Stream source, string targetFile, long totalBytes, IProgress<long> progress)
        {
            await using var destination = new FileStream(targetFile, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;

            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read));
                totalRead += read;
                progress.Report(totalRead);
            }
        }

        private static string generateHelpOutput()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("\n\nS3CLI Help");
            sb.AppendLine("===========================");
            sb.AppendLine("This CLI utility can be used in automation systems to upload a file to an S3 bucket, or download a file from any URL.");
            sb.AppendLine("This is an open source project. See https://github.com/c0der4t/S3CLI");
            sb.AppendLine();
            sb.AppendLine("Usage (upload):");
            sb.AppendLine(".\\S3CLI.exe -bucket testbucket -url \"https://s3.eu-west-1.wasabisys.com\" -key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb -file \"C:\\temp\\test.txt\" [-s3Path testfolder/]");
            sb.AppendLine("\tbucket\tThe name of the bucket to target in the upload");
            sb.AppendLine("\turl\tThe endpoint of your S3 provider");
            sb.AppendLine("\tkey\tThe API user key for your s3 provider");
            sb.AppendLine("\tsecret\tThe API secret key for your s3 provider");
            sb.AppendLine("\tfile\tThe full path to the file you would like to upload (folders are not supported yet)");
            sb.AppendLine("\ts3Path\t[OPTIONAL] If you'd like to put the file in a specific location in S3, define it here. This defaults to '/'");
            sb.AppendLine();
            sb.AppendLine("Usage (download):");
            sb.AppendLine(".\\S3CLI.exe -download -url \"https://bucket.s3.eu-west-1.wasabisys.com/path/file.txt\" -output \"C:\\temp\\file.txt\" [-key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb]");
            sb.AppendLine("\tdownload\t[REQUIRED] Switch the utility into download mode");
            sb.AppendLine("\turl\tThe full URL of the file to download (public/presigned, or an S3 URL with -key/-secret)");
            sb.AppendLine("\toutput\tThe full path of the file to write. Missing parent folders are created automatically");
            sb.AppendLine("\tkey\t[OPTIONAL] The API user key, required for private S3 objects");
            sb.AppendLine("\tsecret\t[OPTIONAL] The API secret key, required for private S3 objects");
            sb.AppendLine("\n\n");
            return sb.ToString();
        }


        private static string FormatBytes(long bytes)
        {
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int counter = 0;
            decimal number = bytes;
            while (Math.Round(number / 1024) >= 1)
            {
                number /= 1024;
                counter++;
            }
            return $"{number:n1} {suffixes[counter]}";
        }

    }


}
