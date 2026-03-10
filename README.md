F.M.S (File Management System) by Khizer
F.M.S is a high-performance console application that scans directories, identifies duplicate files using parallel MD5 hashing, and provides an interactive search interface with AND/OR/NOT operators. It is designed for speed and efficiency, leveraging modern .NET features like Channel, ConcurrentDictionary, and parallel I/O.

Features
Recursive directory scanning – walks through all subdirectories.

Parallel file hashing – uses MD5 with intelligent caching (based on file size and last write time) to avoid rehashing unchanged files.

Duplicate detection – groups files by hash and flags duplicates.

Live search – filter files by name using AND, OR, NOT operators.

Filter by extension – e.g., .txt,.log.

Sort results – by Name, Size, Creation Date, or Last Modified (ascending/descending).

Paged display – view results 10 at a time.

Export to CSV – save search results to a file.

Configurable I/O concurrency – tune for your storage (NVMe, SSD, HDD).

Requirements
.NET 7.0 SDK or later (the project uses C# 11 features like required and collection expressions).

Windows, Linux, or macOS (tested on Windows).

Installation
Clone the repository

bash
git clone https://github.com/khizer12/File-Management-System.git
cd FMS
Build the project

bash
dotnet build -c Release
Run the application

bash
dotnet run --project Program.cs
Alternatively, publish a self-contained executable:

bash
dotnet publish -c Release -r win-x64 --self-contained true
Then run the generated .exe (or equivalent for your OS).

Usage
When you start the program, you will be prompted to enter a directory path to scan:

text
Enter the DIRECTORY to scan: C:\Users\Example\Documents
The scanner will collect all files and then compute hashes in parallel. This may take a few minutes for large directories.

Once scanning is complete, you enter the live search mode. Type queries to filter the file list.

Search Syntax
Simple term – report finds files containing "report".

AND – budget AND 2024 finds files containing both "budget" and "2024".

OR – invoice OR receipt finds files containing either term.

NOT – project NOT draft finds files with "project" but not "draft".

You can combine them, e.g., budget AND (2024 OR 2025) NOT draft – but note that parentheses are not supported; the parser splits on AND first, then OR, then NOT (simple left-to-right logic). For most cases this works intuitively.

Example Session
text
Live search is available. Type your queries or 'exit' to quit.

Enter search query (use AND, OR, NOT): report AND 2024
Extensions (e.g., .txt,.log) or leave blank: .pdf,.docx
Sort by (Name / Size / Created / LastModified): Created
Sort descending? (y/n): y

Found 24 matching files.

File Path                                                       Size         Created  Dup?
----------------------------------------------------------------------------------------------------
C:\Users\...\annual_report_2024.pdf                          1.23 MB  2024-01-15 09:30  [DUP]
C:\Users\...\Q2_report_2024.docx                            512 KB    2024-04-10 14:22
...

Show next 10? (y/n): n

Export these results to CSV? (y/n): y
Report exported to SearchResults.csv
Configuration
In the code, you can adjust the maxConcurrentIO parameter when creating the DuplicateFinder:

csharp
FileManagementSystem.DuplicateFinder finder = new(maxConcurrentIO: 64);
Recommended values based on your drive:

NVMe SSD – 64 (default)

SATA SSD – 32

HDD – 4–8

This controls the number of parallel file reads during hashing. Tune it to balance speed and system responsiveness.

How It Works
DirectoryScanner.CollectFiles – recursively enumerates all files using a queue to avoid stack overflows.

FileRegistry – stores FileRecord objects in a thread-safe dictionary.

DuplicateFinder – processes files through a Channel, hashes them with MD5 (caching based on size + last write), and maintains a map of hash → list of files.

FileIndexer – performs in‑memory LINQ searches with support for AND/OR/NOT operators.

ReportGenerator – exports results to CSV with proper escaping.

Contributing
Contributions are welcome! Feel free to open issues or submit pull requests. Areas for improvement:

Add support for regular expressions in search.

Implement a GUI or web interface.

Add more hash algorithms (SHA‑256, etc.).

Improve operator parsing with parentheses.

License
This project is licensed under the MIT License – see the LICENSE file for details. (If you don't have a license yet, consider adding one.)

Author: Khizer
Date: 2025
Note: This tool was created for educational and practical file management purposes. Use at your own risk.
