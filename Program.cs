using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

Console.Title = "F.M.S By Khizer";

string directoryPath;
do
{
    Console.Write("Enter the DIRECTORY to scan: ");
    directoryPath = Console.ReadLine() ?? "";
    if (!Directory.Exists(directoryPath))
        Console.WriteLine("Directory does not exist. Try again.");
} while (!Directory.Exists(directoryPath));

FileManagementSystem.FileRegistry registry = new();

// Tune maxConcurrentIO based on your drive:
// - NVMe SSD: 64 (default)
// - SATA SSD: 32
// - HDD: 4-8
FileManagementSystem.DuplicateFinder finder = new(maxConcurrentIO: 64);

Console.WriteLine("Scanning directories...");
var filePaths = FileManagementSystem.DirectoryScanner.CollectFiles(directoryPath);
Console.WriteLine($"Found {filePaths.Count} files. Enqueueing for parallel hashing...");

foreach (var path in filePaths)
{
    var file = FileManagementSystem.DirectoryScanner.CreateFileRecord(path);
    if (file != null)
    {
        registry.AddOrUpdate(file);
        finder.AddOrUpdateFile(file);
    }
}

finder.CompleteAdding();

Console.WriteLine($"Hashing {filePaths.Count} files in parallel... This may take a few minutes.");
await finder.WaitForCompletionAsync();
Console.WriteLine($"Scan complete. Processed {registry.GetTotalFiles()} files.\n");

FileManagementSystem.FileIndexer indexer = new(registry);

// Main search loop
Console.Write("Live search is available. Type your queries or 'exit' to quit.");
while (true)
{
    Console.Write("\nEnter search query (use AND, OR, NOT): ");
    string? queryInput = Console.ReadLine();
    if (string.IsNullOrEmpty(queryInput)) continue;

    string query = queryInput.Trim();
    if (query.Equals("exit", StringComparison.OrdinalIgnoreCase))
        break;

    Console.Write("Extensions (e.g., .txt,.log) or leave blank: ");
    string extInput = Console.ReadLine() ?? "";
    List<string>? exts = null;
    if (!string.IsNullOrWhiteSpace(extInput))
        exts = [.. extInput.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim())]; // IDE0300/IDE0305: collection expression

    Console.Write("Sort by (Name / Size / Created / LastModified): ");
    string sortInput = Console.ReadLine() ?? "";
    Enum.TryParse(sortInput, true, out FileManagementSystem.SortBy sortBy);

    Console.Write("Sort descending? (y/n): ");
    string descInput = Console.ReadLine() ?? "";
    bool descending = descInput.Equals("y", StringComparison.OrdinalIgnoreCase);

    var options = new FileManagementSystem.SearchOptions
    {
        Query = query,
        Extensions = exts,
        SortOption = sortBy,
        SortDescending = descending
    };

    var results = indexer.Search(options);
    Console.WriteLine($"\nFound {results.Count} matching files.");

    if (results.Count == 0) continue;

    // Display header
    Console.WriteLine("\n{0,-60} {1,12} {2,19}  {3}", "File Path", "Size", "Created", "Dup?");
    Console.WriteLine(new string('-', 100));

    int pageSize = 10;
    int totalDisplayed = 0;
    bool showMore = true;

    while (showMore)
    {
        var page = results.Skip(totalDisplayed).Take(pageSize);
        foreach (var file in page)
        {
            string path = TruncatePath(file.FullPath, 60);
            string size = FormatSize(file.Size);
            string created = file.Created.ToString("yyyy-MM-dd HH:mm");
            string dup = finder.IsDuplicate(file) ? "[DUP]" : "";
            Console.WriteLine($"{path,-60} {size,12} {created,19}  {dup}");
            totalDisplayed++;
        }

        if (totalDisplayed >= results.Count)
            break;

        Console.Write("\nShow next 10? (y/n): ");
        if (Console.ReadLine()?.Trim().ToLower() != "y")
            break;
    }

    Console.Write("\nExport these results to CSV? (y/n): ");
    string export = Console.ReadLine() ?? "";
    if (export.Equals("y", StringComparison.OrdinalIgnoreCase))
        FileManagementSystem.ReportGenerator.ExportToCsv("SearchResults.csv", results);
}

Console.WriteLine("\nExiting. Press any key...");
Console.ReadKey();

// Helper methods
static string FormatSize(long bytes)
{
    string[] sizes = { "B", "KB", "MB", "GB", "TB" };
    double len = bytes;
    int order = 0;
    while (len >= 1024 && order < sizes.Length - 1)
    {
        order++;
        len /= 1024;
    }
    return $"{len:0.##} {sizes[order]}";
}

static string TruncatePath(string path, int maxLength)
{
    if (path.Length <= maxLength)
        return path;

    int half = (maxLength - 3) / 2;
    return $"{path[..half]}...{path[^half..]}";
}

namespace FileManagementSystem
{
    public class FileRecord
    {
        public required string Name { get; set; }
        public required string FullPath { get; set; }
        public required string Extension { get; set; }
        public long Size { get; set; }
        public DateTime Created { get; set; }
        public DateTime LastModified { get; set; }
        public DateTime LastAccessed { get; set; }
        public bool IsReadOnly { get; set; }
    }

    public class FileRegistry
    {
        private readonly ConcurrentDictionary<string, FileRecord> _files = new(StringComparer.OrdinalIgnoreCase);
        public void AddOrUpdate(FileRecord file) => _files.AddOrUpdate(file.FullPath, file, (_, _) => file);
        public IReadOnlyCollection<FileRecord> GetAllFiles() => _files.Values.ToList();
        public int GetTotalFiles() => _files.Count;
    }

    public enum SortBy { Name, Size, Created, LastModified }

    public class SearchOptions
    {
        public string Query { get; set; } = "";
        public List<string>? Extensions { get; set; }
        public SortBy SortOption { get; set; } = SortBy.Name;
        public bool SortDescending { get; set; } = false;
    }

    public static class DirectoryScanner
    {
        public static List<string> CollectFiles(string rootPath)
        {
            var files = new List<string>();
            var folders = new Queue<string>();
            folders.Enqueue(rootPath);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (folders.Count > 0)
            {
                string current = folders.Dequeue();

                string fullPath;
                try { fullPath = Path.GetFullPath(current); }
                catch { continue; }
                if (!visited.Add(fullPath)) continue;

                try
                {
                    files.AddRange(Directory.EnumerateFiles(current));
                    foreach (var dir in Directory.EnumerateDirectories(current))
                        folders.Enqueue(dir);
                }
                catch (UnauthorizedAccessException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error scanning folder {current}: {ex.Message}");
                }
            }
            return files;
        }

        public static FileRecord? CreateFileRecord(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return new FileRecord
                {
                    Name = info.Name,
                    FullPath = info.FullName,
                    Extension = info.Extension,
                    Size = info.Length,
                    Created = info.CreationTime,
                    LastModified = info.LastWriteTime,
                    LastAccessed = info.LastAccessTime,
                    IsReadOnly = info.IsReadOnly
                };
            }
            catch
            {
                return null;
            }
        }
    }

    public class FileIndexer(FileRegistry registry)
    {
        public List<FileRecord> Search(SearchOptions options)
        {
            var files = registry.GetAllFiles().AsEnumerable();

            if (!string.IsNullOrEmpty(options.Query))
                files = ApplyAdvancedOperators(files, options.Query);

            if (options.Extensions != null && options.Extensions.Count > 0)
                files = files.Where(f => options.Extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase));

            files = options.SortOption switch
            {
                SortBy.Size => options.SortDescending ? files.OrderByDescending(f => f.Size) : files.OrderBy(f => f.Size),
                SortBy.Created => options.SortDescending ? files.OrderByDescending(f => f.Created) : files.OrderBy(f => f.Created),
                SortBy.LastModified => options.SortDescending ? files.OrderByDescending(f => f.LastModified) : files.OrderBy(f => f.LastModified),
                _ => options.SortDescending ? files.OrderByDescending(f => f.Name) : files.OrderBy(f => f.Name)
            };

            return [.. files]; 
        }

        private static IEnumerable<FileRecord> ApplyAdvancedOperators(IEnumerable<FileRecord> files, string query)
        {
            string normalised = RegexPatterns.And().Replace(query, "AND");
            normalised = RegexPatterns.Or().Replace(normalised, "OR");
            normalised = RegexPatterns.Not().Replace(normalised, "NOT");

            var andParts = normalised.Split([" AND "], StringSplitOptions.RemoveEmptyEntries);
            IEnumerable<FileRecord> result = files;

            foreach (var part in andParts)
            {
                var orParts = part.Split([" OR "], StringSplitOptions.RemoveEmptyEntries);
                result = result.Where(f => orParts.Any(op => f.Name.Contains(op.Trim(), StringComparison.OrdinalIgnoreCase)));
            }

            var notParts = normalised.Split([" NOT "], StringSplitOptions.RemoveEmptyEntries);
            if (notParts.Length > 1)
            {
                foreach (var np in notParts.Skip(1))
                    result = result.Where(f => !f.Name.Contains(np.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            return result;
        }
    }

    internal static partial class RegexPatterns
    {
        [GeneratedRegex(@"\band\b", RegexOptions.IgnoreCase)] public static partial Regex And();
        [GeneratedRegex(@"\bor\b", RegexOptions.IgnoreCase)] public static partial Regex Or();
        [GeneratedRegex(@"\bnot\b", RegexOptions.IgnoreCase)] public static partial Regex Not();
    }

    public class DuplicateFinder : IAsyncDisposable
    {
        private readonly ConcurrentDictionary<string, List<FileRecord>> _duplicates = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _hashCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _previousHash = new(StringComparer.OrdinalIgnoreCase);
        private readonly Lock _dupLock = new();
        private readonly ConcurrentDictionary<string, (long Size, DateTime LastWrite, string Hash)> _metadataCache = new();
        private const long MaxHashSize = 1024L * 1024 * 1024; // 1 GB

        private readonly Channel<FileRecord> _fileChannel = Channel.CreateUnbounded<FileRecord>();
        private readonly SemaphoreSlim _ioSemaphore;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _processorTask;
        private int _disposed;

        public DuplicateFinder(int maxConcurrentIO = 64)
        {
            _ioSemaphore = new SemaphoreSlim(maxConcurrentIO, maxConcurrentIO);
            _processorTask = Task.Run(ProcessFileChannel);
        }

        private async Task ProcessFileChannel()
        {
            var reader = _fileChannel.Reader;
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = Environment.ProcessorCount * 2,
                CancellationToken = _cts.Token
            };

            await Parallel.ForEachAsync(ReadAllAsync(reader), options, async (file, token) =>
            {
                await _ioSemaphore.WaitAsync(token);
                try
                {
                    await Task.Run(() => ProcessSingleFile(file), token);
                }
                finally
                {
                    _ioSemaphore.Release();
                }
            });
        }

        private async IAsyncEnumerable<FileRecord> ReadAllAsync(ChannelReader<FileRecord> reader)
        {
            await foreach (var file in reader.ReadAllAsync(_cts.Token))
                yield return file;
        }

        private void ProcessSingleFile(FileRecord file)
        {
            string newHash = ComputeFileHashWithCache(file);

            lock (_dupLock)
            {
                _previousHash.TryGetValue(file.FullPath, out string? oldHash);

                if (!string.IsNullOrEmpty(oldHash) && oldHash != newHash)
                {
                    if (_duplicates.TryGetValue(oldHash, out var oldList))
                    {
                        lock (oldList) oldList.RemoveAll(f => f.FullPath == file.FullPath);
                        if (oldList.Count == 0)
                            _duplicates.TryRemove(oldHash, out _);
                    }
                }

                if (!string.IsNullOrEmpty(newHash))
                {
                    _hashCache[file.FullPath] = newHash;
                    _previousHash[file.FullPath] = newHash;

                    if (!_duplicates.TryGetValue(newHash, out var list))
                    {
                        list = [file]; 
                        _duplicates[newHash] = list;
                    }
                    else
                    {
                        lock (list) if (!list.Any(f => f.FullPath == file.FullPath)) list.Add(file);
                    }
                }
            }
        }

        private string ComputeFileHashWithCache(FileRecord file)
        {
            try
            {
                var info = new FileInfo(file.FullPath);
                if (_metadataCache.TryGetValue(file.FullPath, out var cached) &&
                    cached.Size == info.Length &&
                    cached.LastWrite == info.LastWriteTime)
                {
                    return cached.Hash;
                }

                if (info.Length > MaxHashSize) return "";

                string hash = ComputeFileHashUltraFast(file.FullPath);
                if (!string.IsNullOrEmpty(hash))
                    _metadataCache[file.FullPath] = (info.Length, info.LastWriteTime, hash);
                return hash;
            }
            catch
            {
                return "";
            }
        }

        private static string ComputeFileHashUltraFast(string path)
        {
            try
            {
                using var fs = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    81920, // 80 KB buffer (optimal for NVMe)
                    FileOptions.Asynchronous | FileOptions.SequentialScan
                );

                using var md5 = MD5.Create();

                if (fs.Length > 10 * 1024 * 1024)
                {
                    byte[] buffer = new byte[81920];
                    int bytesRead;
                    while ((bytesRead = fs.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        md5.TransformBlock(buffer, 0, bytesRead, null, 0);
                    }
                    md5.TransformFinalBlock([], 0, 0);
                    return Convert.ToHexString(md5.Hash!).ToLowerInvariant();
                }

                return Convert.ToHexString(md5.ComputeHash(fs)).ToLowerInvariant();
            }
            catch
            {
                return "";
            }
        }

        public void AddOrUpdateFile(FileRecord file) => _fileChannel.Writer.TryWrite(file);
        public void CompleteAdding() => _fileChannel.Writer.TryComplete();
        public async Task WaitForCompletionAsync() => await _processorTask;

        public bool IsDuplicate(FileRecord file)
        {
            if (_hashCache.TryGetValue(file.FullPath, out string? hash) && !string.IsNullOrEmpty(hash))
            {
                lock (_dupLock)
                    return _duplicates.TryGetValue(hash, out var list) && list.Count > 1;
            }
            return false;
        }

        public List<List<FileRecord>> GetAllDuplicates()
        {
            lock (_dupLock)
                return [.. _duplicates.Values.Where(l => l.Count > 1).Select(l => l.ToList())];
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _cts.Cancel();
                try { await _processorTask; } catch (OperationCanceledException) { }
                _cts.Dispose();
                _ioSemaphore.Dispose();
                GC.SuppressFinalize(this); // CA1816
            }
        }
    }

    public static class ReportGenerator
    {
        public static void ExportToCsv(string path, IEnumerable<FileRecord> files)
        {
            try
            {
                using var writer = new StreamWriter(path, false, Encoding.UTF8);
                writer.WriteLine("Name,FullPath,Extension,Size,Created,LastModified,LastAccessed,IsReadOnly");
                foreach (var f in files)
                    writer.WriteLine($"{EscapeCsvField(f.Name)},{EscapeCsvField(f.FullPath)},{EscapeCsvField(f.Extension)},{f.Size},{f.Created:O},{f.LastModified:O},{f.LastAccessed:O},{f.IsReadOnly}");
                Console.WriteLine($"Report exported to {path}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to export report: {ex.Message}");
            }
        }

        private static string EscapeCsvField(string field)
        {
            if (field.Contains(',') || field.Contains('"') || field.Contains('\n'))
                return $"\"{field.Replace("\"", "\"\"")}\"";
            return field;
        }
    }
}