using System;
using System.IO;
using System.Collections.Generic;
using System.Security;

class Program
{
    static void Main(string[] args)
    {
        Console.Title = "F.M.E By Khizer";

        string path;
        do
        {
            Console.Write("Enter your File/Directory path: ");
            path = Console.ReadLine();

            if (!Directory.Exists(path))
            {
                Console.WriteLine("The path provided does not exist. Please try again.");
            }
        } while (!Directory.Exists(path));

        FileRegistry registry = new FileRegistry();
        DirectoryScanner scanner = new DirectoryScanner(registry);

        scanner.Scan(path);

        Console.WriteLine("\nScan complete.");
        Console.WriteLine($"Total files found: {registry.GetTotalFiles()}");

        string parentDir = Path.GetDirectoryName(path);
        Console.WriteLine("Parent Directory: " + parentDir);

        Console.ReadKey();
    }
}

public class FileRecord
{
    public string Name { get; set; }
    public string FullPath { get; set; }
    public long Size { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
    public DateTime LastAccessed { get; set; }
    public string Extension { get; set; }
    public bool IsReadOnly { get; set; }
}

public class FileRegistry
{
    private List<FileRecord> files;

    public FileRegistry()
    {
        files = new List<FileRecord>();
    }

    public void AddFile(FileRecord file)
    {
        files.Add(file);
    }

    public List<FileRecord> GetAllFiles()
    {
        return files;
    }

    public int GetTotalFiles()
    {
        return files.Count;
    }
}

public class DirectoryScanner
{
    private readonly FileRegistry registry;

    public DirectoryScanner(FileRegistry registry)
    {
        this.registry = registry;
    }

    public void Scan(string rootPath)
    {
        Queue<string> folders = new Queue<string>();
        folders.Enqueue(rootPath);

        while (folders.Count > 0)
        {
            string folder = folders.Dequeue();
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    var info = new FileInfo(file);
                    var record = new FileRecord
                    {
                        Name = info.Name,
                        FullPath = info.FullName,
                        Size = info.Length,
                        Created = info.CreationTime,
                        LastModified = info.LastWriteTime,
                        LastAccessed = info.LastAccessTime,
                        Extension = info.Extension,
                        IsReadOnly = info.IsReadOnly
                    };
                    registry.AddFile(record);
                    Console.WriteLine($"File: {record.FullPath} | {record.Size} bytes");
                }

                foreach (var dir in Directory.EnumerateDirectories(folder))
                {
                    Console.WriteLine("Dir: " + dir);
                    folders.Enqueue(dir);
                }
            }
            catch (UnauthorizedAccessException)
            {
                Console.WriteLine("Access denied: " + folder);
            }
            catch (DirectoryNotFoundException)
            {
                Console.WriteLine("Directory not found: " + folder);
            }
            catch (FileNotFoundException)
            {
                Console.WriteLine("File not found (may have been deleted): " + folder);
            }
            catch (PathTooLongException ex)
            {
                Console.WriteLine("Path too long: " + folder + " | " + ex.Message);
            }
            catch (IOException ex)
            {
                Console.WriteLine("I/O error: " + folder + " | " + ex.Message);
            }
            catch (SecurityException ex)
            {
                Console.WriteLine("Security exception: " + folder + " | " + ex.Message);
            }
        }
    }
}