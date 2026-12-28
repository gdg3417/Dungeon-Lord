using System;
using System.IO;
using System.Collections.Generic;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public interface ISpatialMigrationFileSystem
    {
        bool Exists(string path);
        byte[] ReadAllBytes(string path);
        void WriteAllBytesDurable(string path, byte[] bytes);
        void ReplaceSameDirectoryAtomic(string stagingPath, string activePath);
        void FlushDirectory(string directoryPath);
        IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults);
        bool IsPathContainedWithoutRedirection(string directoryPath, string path);
        void MoveSameDirectoryAtomic(string sourcePath, string destinationPath);
        void DeleteFile(string path);
    }

    public sealed class RuntimeSpatialMigrationFileSystem : ISpatialMigrationFileSystem
    {
        public bool Exists(string path) => File.Exists(path);
        public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);
        public void WriteAllBytesDurable(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
        }
        public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath)
        {
            if (!string.Equals(Path.GetFullPath(Path.GetDirectoryName(stagingPath)),
                Path.GetFullPath(Path.GetDirectoryName(activePath)), PlatformPathComparison)) throw new IOException();
            File.Replace(stagingPath, activePath, null);
        }
        public void FlushDirectory(string directoryPath)
        {
            // Never report DurableVerified when the managed runtime cannot provide directory fsync.
            // Supported platforms must inject an implementation with a real durability primitive.
            throw new PlatformNotSupportedException();
        }
        public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults)
        {
            if (maximumResults < 0) throw new ArgumentOutOfRangeException(nameof(maximumResults));
            var paths = new List<string>(Math.Min(maximumResults, 256));
            foreach (string path in Directory.EnumerateFiles(directoryPath, searchPattern,
                SearchOption.TopDirectoryOnly))
            {
                if (paths.Count == maximumResults) throw new IOException();
                paths.Add(path);
            }
            paths.Sort(StringComparer.Ordinal);
            return paths;
        }
        public bool IsPathContainedWithoutRedirection(string directoryPath, string path)
        {
            string directory = Path.GetFullPath(directoryPath);
            string candidate = Path.GetFullPath(path);
            string prefix = directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? directory : directory + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(prefix, PlatformPathComparison)) return false;
            for (string current = candidate; !string.Equals(current, directory, PlatformPathComparison);
                current = Path.GetDirectoryName(current))
            {
                if (string.IsNullOrEmpty(current)) return false;
                if (File.Exists(current) || Directory.Exists(current))
                {
                    FileAttributes attributes = File.GetAttributes(current);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) return false;
                }
            }
            return true;
        }
        public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath)
        {
            if (!string.Equals(Path.GetFullPath(Path.GetDirectoryName(sourcePath)),
                Path.GetFullPath(Path.GetDirectoryName(destinationPath)), PlatformPathComparison))
                throw new IOException();
            File.Move(sourcePath, destinationPath);
        }
        public void DeleteFile(string path) => File.Delete(path);
        private static StringComparison PlatformPathComparison => Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }

    // The old save upgrade is gone. The save screens still name these two reasons.
    public static class DetachedSpatialMigrationTransaction
    {
        public const string NoTrustedPayloadReason = "gd66.transaction.no_trusted_active_payload";
        public const string PathInvalidReason = "gd66.transaction.path_invalid";
    }
}
