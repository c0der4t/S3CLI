using Amazon.Runtime;
using Amazon.Runtime.Internal;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;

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
            string configPath = "";
            string uploadUrl = "";
            bool download = false;
            bool generateConfig = false;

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
                    case "-CONFIG":
                        configPath = args[counter + 1];
                        break;
                    case "-UPLOADURL":
                        uploadUrl = args[counter + 1];
                        break;
                    case "-DOWNLOAD":
                        download = true;
                        break;
                    case "-GENERATECONFIG":
                        generateConfig = true;
                        break;
                    case "-VERSION":
                        Console.WriteLine(GetVersion());
                        return;
                    case "-HELP":
                        Console.Write(generateHelpOutput());
                        return;
                    default:
                        break;
                }
                counter++;
            }

            if (generateConfig)
            {
                GenerateConfigFile(output, url, bucket, key, secret, s3path);
                return;
            }

            // Load values from a JSON config file. Command-line flags take
            // precedence: the file only fills in what was not passed on the CLI.
            if (!string.IsNullOrEmpty(configPath))
            {
                try
                {
                    var config = ConfigFile.Load(configPath);
                    if (string.IsNullOrEmpty(url)) url = config.Url;
                    if (string.IsNullOrEmpty(bucket)) bucket = config.Bucket;
                    if (string.IsNullOrEmpty(key)) key = config.Key;
                    if (string.IsNullOrEmpty(secret)) secret = config.Secret;
                    if (string.IsNullOrEmpty(s3path)) s3path = config.S3Path;
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Failed to read config file {configPath} ({e.Message})");
                    return;
                }
            }

            if (!string.IsNullOrEmpty(uploadUrl))
            {
                if (string.IsNullOrEmpty(filepath))
                {
                    Console.WriteLine("A file to upload is required. Required: -uploadUrl, -file\nUse -help for usage");
                    return;
                }

                if (!uploadUrl.Contains("https://"))
                {
                    Console.WriteLine("Upload URL must include https://");
                    return;
                }

                try
                {
                    await UploadFileToPresignedUrl(filepath, uploadUrl);
                }
                catch (Exception e)
                {
                    Console.WriteLine($"{e.Message}");
                }
                return;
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

        /// <summary>
        /// Uploads a file by HTTP PUT to a presigned URL. A presigned URL carries
        /// its own credentials in the query string, so no key/secret or bucket is
        /// required. No Content-Type is sent because a mismatched header would
        /// invalidate the signature.
        /// </summary>
        private static async Task UploadFileToPresignedUrl(string filePath, string presignedUrl)
        {
            if (!File.Exists(filePath))
            {
                throw new Exception($"File not found: {filePath}");
            }

            var fileInfo = new FileInfo(filePath);
            var totalBytes = fileInfo.Length;
            var fileName = Path.GetFileName(filePath);

            Console.WriteLine($"Starting upload: {fileName} ({FormatBytes(totalBytes)})");

            var startTime = DateTime.Now;
            var lastUpdate = DateTime.Now;

            using var httpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

            try
            {
                await using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var content = new ProgressStreamContent(fileStream, totalBytes,
                    new Progress<long>(sent =>
                    {
                        var now = DateTime.Now;

                        //Prevent excessive updates on screen
                        if ((now - lastUpdate).TotalMilliseconds < 100) return;
                        lastUpdate = now;

                        var elapsed = now - startTime;
                        var speed = sent / Math.Max(elapsed.TotalSeconds, 0.001);
                        var percentComplete = totalBytes > 0 ? (double)sent / totalBytes * 100 : 0;
                        var eta = totalBytes > 0
                            ? TimeSpan.FromSeconds((totalBytes - sent) / Math.Max(speed, 0.001))
                            : TimeSpan.Zero;

                        var progressWidth = 30;
                        var filled = (int)(percentComplete / 100 * progressWidth);
                        var progressBar = new string('█', filled) + new string('░', progressWidth - filled);

                        Console.Write($"\r[{progressBar}] {percentComplete:F1}% " +
                                      $"{FormatBytes(sent)}/{FormatBytes(totalBytes)} " +
                                      $"({FormatBytes((long)speed)}/s, ETA: {eta:mm\\:ss})");
                    }));

                var request = new HttpRequestMessage(HttpMethod.Put, presignedUrl) { Content = content };
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync();
                    var detail = string.IsNullOrWhiteSpace(body) ? "" : $" - {body.Trim()}";
                    throw new Exception($"HTTP {(int)response.StatusCode} ({response.ReasonPhrase}){detail}");
                }

                var progressBar = new string('█', 30);
                Console.Write($"\r[{progressBar}] {100:F1}% " +
                              $"{FormatBytes(totalBytes)}/{FormatBytes(totalBytes)} " +
                              $"({FormatBytes((long)0)}/s, ETA: 00:00)");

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

        /// <summary>
        /// Writes a JSON config template for use with -config. Values supplied on
        /// the command line are used as-is; any value left blank is prompted for
        /// interactively. Pressing Enter at a prompt leaves that field empty, so
        /// the file can also be produced as a blank template.
        /// </summary>
        private static void GenerateConfigFile(string outputPath, string url, string bucket, string key, string secret, string s3path)
        {
            var targetFile = string.IsNullOrEmpty(outputPath) ? "s3cli.json" : outputPath;
            targetFile = Path.GetFullPath(targetFile);

            var targetDir = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrEmpty(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            Console.WriteLine("S3CLI config generator");
            Console.WriteLine("======================");
            Console.WriteLine("Press Enter to leave a value empty. The file can be edited later.");
            Console.WriteLine($"Writing to: {targetFile}");
            Console.WriteLine();

            url = PromptForValue("url (S3 endpoint)", url, mask: false);

            // The endpoint is validated the same way as during normal operation,
            // but a blank value is allowed (blank template).
            if (!string.IsNullOrEmpty(url) && !url.Contains("https://"))
            {
                Console.WriteLine("URL must include https:// -- leaving this field empty.");
                url = "";
            }

            bucket = PromptForValue("bucket", bucket, mask: false);
            key = PromptForValue("key", key, mask: false);
            secret = PromptForValue("secret", secret, mask: true);
            s3path = PromptForValue("s3Path (optional)", s3path, mask: false);

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"url\": {JsonString(url)},");
            sb.AppendLine($"  \"bucket\": {JsonString(bucket)},");
            sb.AppendLine($"  \"key\": {JsonString(key)},");
            sb.AppendLine($"  \"secret\": {JsonString(secret)},");
            sb.AppendLine($"  \"s3Path\": {JsonString(s3path)}");
            sb.AppendLine("}");

            File.WriteAllText(targetFile, sb.ToString());
            Console.WriteLine();
            Console.WriteLine($"Config file written: {targetFile}");
            Console.WriteLine($"Use it with: S3CLI -config \"{targetFile}\" ...");
        }

        /// <summary>
        /// Returns a value for a field: an already-supplied value is kept, a blank
        /// one is read from the console. Secret input is masked.
        /// </summary>
        private static string PromptForValue(string label, string current, bool mask)
        {
            if (!string.IsNullOrEmpty(current))
            {
                Console.WriteLine($"{label}: (provided on command line)");
                return current;
            }

            Console.Write($"{label}: ");
            return mask ? ReadMaskedLine() : (Console.ReadLine() ?? "").Trim();
        }

        // Reads a line from the console without echoing it back to the screen.
        // Falls back to a normal read when input is redirected (piped/CI), where
        // Console.ReadKey is unavailable.
        private static string ReadMaskedLine()
        {
            if (Console.IsInputRedirected)
            {
                return (Console.ReadLine() ?? "").Trim();
            }

            var sb = new StringBuilder();
            while (true)
            {
                var keyInfo = Console.ReadKey(intercept: true);

                if (keyInfo.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    break;
                }

                if (keyInfo.Key == ConsoleKey.Backspace)
                {
                    if (sb.Length > 0)
                    {
                        sb.Length--;
                        Console.Write("\b \b");
                    }
                    continue;
                }

                if (!char.IsControl(keyInfo.KeyChar))
                {
                    sb.Append(keyInfo.KeyChar);
                    Console.Write('*');
                }
            }
            return sb.ToString();
        }

        // Serializes a string as a JSON string literal (escapes quotes/backslashes).
        private static string JsonString(string value)
        {
            // Relaxed encoder keeps quotes/backslashes readable (\" rather than \u0022),
            // which matters for a file users are expected to hand-edit.
            var options = new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            return JsonSerializer.Serialize(value ?? "", options);
        }

        /// <summary>
        /// The application version, read from the assembly's informational version
        /// which MSBuild stamps from the csproj &lt;Version&gt; property. Bump the
        /// version in S3CLI.csproj and everything (this flag, the assembly, the
        /// release tag convention) stays in sync from that one place.
        /// </summary>
        private static string GetVersion()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            // The informational version may carry a "+<commit-sha>" suffix from
            // source-link; strip it so the flag prints a clean "S3CLI 2.1.0".
            if (!string.IsNullOrEmpty(info))
            {
                var plus = info.IndexOf('+');
                return plus >= 0 ? info.Substring(0, plus) : info;
            }

            return assembly.GetName().Version?.ToString(3) ?? "unknown";
        }

        private static string generateHelpOutput()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("\n\nS3CLI Help");
            sb.AppendLine("===========================");
            sb.AppendLine("This CLI utility can be used in automation systems to upload a file to an S3 bucket, or download a file from any URL.");
            sb.AppendLine("This is an open source project. See https://github.com/c0der4t/S3CLI");
            sb.AppendLine();
            sb.AppendLine("Usage (general):");
            sb.AppendLine(".\\S3CLI.exe [-version] [-help]");
            sb.AppendLine("\tversion\tPrint the S3CLI version and exit");
            sb.AppendLine("\thelp\tPrint this help and exit");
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
            sb.AppendLine("Usage (upload to a presigned URL):");
            sb.AppendLine(".\\S3CLI.exe -uploadUrl \"https://s3.eu-west-1.wasabisys.com/bucket/file.txt?X-Amz-Signature=...\" -file \"C:\\temp\\test.txt\"");
            sb.AppendLine("\tuploadUrl\tThe full presigned URL to PUT the file to. Its credentials are embedded, so no -key/-secret are needed");
            sb.AppendLine("\tfile\tThe full path to the file you would like to upload");
            sb.AppendLine();
            sb.AppendLine("Usage (download):");
            sb.AppendLine(".\\S3CLI.exe -download -url \"https://bucket.s3.eu-west-1.wasabisys.com/path/file.txt\" -output \"C:\\temp\\file.txt\" [-key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb]");
            sb.AppendLine("\tdownload\t[REQUIRED] Switch the utility into download mode");
            sb.AppendLine("\turl\tThe full URL of the file to download (public/presigned, or an S3 URL with -key/-secret)");
            sb.AppendLine("\toutput\tThe full path of the file to write. Missing parent folders are created automatically");
            sb.AppendLine("\tkey\t[OPTIONAL] The API user key, required for private S3 objects");
            sb.AppendLine("\tsecret\t[OPTIONAL] The API secret key, required for private S3 objects");
            sb.AppendLine();
            sb.AppendLine("Usage (config file):");
            sb.AppendLine(".\\S3CLI.exe -config \"C:\\temp\\s3cli.json\" ...");
            sb.AppendLine("\tconfig\t[OPTIONAL] Path to a JSON file providing any of: url, bucket, key, secret, s3Path.");
            sb.AppendLine("\t\tValues passed on the command line always take precedence over the file.");
            sb.AppendLine("\t\tExample file:");
            sb.AppendLine("\t\t{");
            sb.AppendLine("\t\t  \"url\": \"https://s3.eu-west-1.wasabisys.com\",");
            sb.AppendLine("\t\t  \"bucket\": \"testbucket\",");
            sb.AppendLine("\t\t  \"key\": \"aaaaaaaaaaaaa\",");
            sb.AppendLine("\t\t  \"secret\": \"bbbbbbbbbbbbbb\",");
            sb.AppendLine("\t\t  \"s3Path\": \"testfolder/\"");
            sb.AppendLine("\t\t}");
            sb.AppendLine();
            sb.AppendLine("Usage (generate a config file):");
            sb.AppendLine(".\\S3CLI.exe -generateConfig [-output \"C:\\temp\\s3cli.json\"]");
            sb.AppendLine("\tgenerateConfig\tInteractively create a JSON config file for use with -config.");
            sb.AppendLine("\t\tPrompts for url, bucket, key, secret and s3Path; press Enter to leave any");
            sb.AppendLine("\t\tfield empty (produces a blank template). The secret is masked as you type.");
            sb.AppendLine("\t\tAny value also passed on the command line is used as-is instead of prompting.");
            sb.AppendLine("\toutput\t[OPTIONAL] Where to write the file. Defaults to s3cli.json in the current directory.");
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

    /// <summary>
    /// Optional JSON configuration so credentials do not have to appear on the
    /// command line (and therefore in shell history / process logs). Any key may
    /// be omitted; command-line flags always take precedence over file values.
    /// </summary>
    internal class ConfigFile
    {
        public string Url { get; set; } = "";
        public string Bucket { get; set; } = "";
        public string Key { get; set; } = "";
        public string Secret { get; set; } = "";
        public string S3Path { get; set; } = "";

        public static ConfigFile Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new Exception("file not found");
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
            }
            catch (JsonException e)
            {
                throw new Exception($"invalid JSON ({e.Message})");
            }

            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new Exception("root element must be a JSON object");
                }

                var config = new ConfigFile
                {
                    Url = GetString(doc.RootElement, "url"),
                    Bucket = GetString(doc.RootElement, "bucket"),
                    Key = GetString(doc.RootElement, "key"),
                    S3Path = GetString(doc.RootElement, "s3Path", "s3path", "path")
                };

                // Accept "secret" or the S3 SDK's "secureKey" spelling.
                config.Secret = GetString(doc.RootElement, "secret", "secureKey", "securekey");

                return config;
            }
        }

        // Case-insensitive lookup over the supplied key names; returns "" if absent.
        private static string GetString(JsonElement root, params string[] names)
        {
            foreach (var property in root.EnumerateObject())
            {
                foreach (var name in names)
                {
                    if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return property.Value.ValueKind == JsonValueKind.String
                            ? property.Value.GetString() ?? ""
                            : property.Value.ToString();
                    }
                }
            }
            return "";
        }
    }

    /// <summary>
    /// A PUT body that reports upload progress as the stream is consumed. Used
    /// for presigned-URL uploads so large files get the same progress feedback
    /// as the S3 TransferUtility path.
    /// </summary>
    internal class ProgressStreamContent : HttpContent
    {
        private readonly Stream _source;
        private readonly long _totalBytes;
        private readonly IProgress<long> _progress;

        public ProgressStreamContent(Stream source, long totalBytes, IProgress<long> progress)
        {
            _source = source;
            _totalBytes = totalBytes;
            _progress = progress;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await SerializeToStreamAsync(stream, context, CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            var buffer = new byte[81920];
            long sent = 0;
            int read;

            while ((read = await _source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                sent += read;
                _progress.Report(sent);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _totalBytes;
            return true;
        }
    }


}
