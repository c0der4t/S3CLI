# S3CLI

This CLI utility can be used in automation systems to upload a file to an S3 bucket, or download a file from any URL (public, presigned, or private S3 objects)

## 📦 Download
Download the latest version [here](https://github.com/c0der4t/S3CLI/releases/latest)

Each release ships a self-contained binary — no .NET installation required:

| Platform | Bundle |
| --- | --- |
| Windows x64 | `S3CLI-win-x64.zip` → `S3CLI.exe` |
| Linux x64 | `S3CLI-linux-x64.zip` → `S3CLI` |
| macOS Intel | `S3CLI-osx-x64.zip` → `S3CLI` |
| macOS Apple Silicon | `S3CLI-osx-arm64.zip` → `S3CLI` |

## ⚠️ Security Considerations

- Reference the "Usage" section: The API key and secret is passed to the S3 CLI utility in **PLAIN TEXT**. This is fine for on demand requests, however this presents issues if used in a system that logs the command in plain text as well.
- This utility does not log API credentials anywhere.
- This utility uses the external Amazon S3 SDK to interact with S3 storage.
- For downloads, `-key`/`-secret` are only required for private S3 objects. Public and presigned URLs are fetched over plain HTTPS without credentials.

## Usage

1. Download the latest version of the utility.
2. Extract the ZIP file
3. From a console like CMD / PowerShell, use the CLI command as illustrated below

### Upload

.\S3CLI.exe -bucket testbucket -url "https://s3.eu-west-1.wasabisys.com" -key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb -file "C:\temp\test.txt" [-s3Path testfolder/]

        bucket  The name of the bucket to target in the upload

        url     The endpoint of your S3 provider

        key     The API user key for your s3 provider

        secret  The API secret key for your s3 provider

        file    The full path to the file you would like to upload (folders are not supported yet)

        s3Path  [OPTIONAL] If you'd like to put the file in a specific location in S3, define it here. This defaults to '/'

### Download

Similar to PowerShell's `Invoke-WebRequest` (`iwr`), this downloads a file from a URL to a local path. Works with any HTTPS URL — public files, presigned URLs, or S3 object URLs (with `-key`/`-secret` for private objects).

.\S3CLI.exe -download -url "https://bucket.s3.eu-west-1.wasabisys.com/path/file.txt" -output "C:\temp\file.txt" [-key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb]

        download [REQUIRED] Switch the utility into download mode

        url      The full URL of the file to download

        output   The full path of the file to write. Missing parent folders are created automatically

        key      [OPTIONAL] The API user key, required for private S3 objects

        secret   [OPTIONAL] The API secret key, required for private S3 objects

Examples:

    # Public / presigned URL (no credentials needed)
    .\S3CLI.exe -download -url "https://example.com/data.csv" -output "C:\temp\data.csv"

    # Private S3 object (endpoint is the S3 service root; bucket is the first path segment)
    .\S3CLI.exe -download -url "https://s3.eu-west-1.wasabisys.com/mybucket/folder/file.txt" -key aaaaaaaaaaaaa -secret bbbbbbbbbbbbbb -output "C:\temp\file.txt"

## Prerequisites

- **None.** This application is published as a fully self-contained, single-file executable with the .NET 10 runtime bundled in — you do **not** need to install the .NET runtime separately.
- You must have S3 compatible storage such as Amazon S3 or Wasabi S3