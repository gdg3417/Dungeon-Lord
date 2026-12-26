using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum SpatialMigrationPlatform { Unsupported, WindowsEditor, WindowsStandalone }

    public static class SpatialMigrationCapabilityReason
    {
        public const string Ready = "gd66.preflight.ready";
        public const string PlatformUnsupported = "gd66.preflight.platform_unsupported";
        public const string PathInvalid = "gd66.preflight.path_invalid";
        public const string PathRedirected = "gd66.preflight.path_redirected";
        public const string VolumeUnsupported = "gd66.preflight.volume_unsupported";
        public const string NativeProbeFailed = "gd66.preflight.native_probe_failed";
    }

    public sealed class SpatialMigrationActivationPreflight
    {
        internal SpatialMigrationActivationPreflight(bool supported, string reason,
            SpatialMigrationPlatform platform, ISpatialMigrationFileSystem fileSystem,
            string qualifiedActiveSavePath = null)
        { IsSupported = supported; Reason = reason; Platform = platform; FileSystem = fileSystem;
          QualifiedActiveSavePath = supported ? qualifiedActiveSavePath : null; }
        public bool IsSupported { get; }
        public string Reason { get; }
        public SpatialMigrationPlatform Platform { get; }
        public ISpatialMigrationFileSystem FileSystem { get; }
        public string QualifiedActiveSavePath { get; }
    }

    public static class SpatialMigrationFileSystemSelector
    {
        public static SpatialMigrationActivationPreflight Evaluate(string activeSavePath)
        {
            RuntimePlatform runtime = Application.platform;
            SpatialMigrationPlatform platform = runtime == RuntimePlatform.WindowsEditor
                ? SpatialMigrationPlatform.WindowsEditor
                : runtime == RuntimePlatform.WindowsPlayer ? SpatialMigrationPlatform.WindowsStandalone
                : SpatialMigrationPlatform.Unsupported;
            return Evaluate(platform, activeSavePath);
        }

        public static SpatialMigrationActivationPreflight Evaluate(SpatialMigrationPlatform platform,
            string activeSavePath)
        {
            var fileSystem = new WindowsSpatialMigrationFileSystem();
            return Evaluate(platform, activeSavePath, fileSystem, fileSystem);
        }

        internal static SpatialMigrationActivationPreflight Evaluate(SpatialMigrationPlatform platform,
            string activeSavePath, IWindowsSpatialMigrationCapabilityProbe probe,
            ISpatialMigrationFileSystem fileSystem)
        {
            if (platform != SpatialMigrationPlatform.WindowsEditor &&
                platform != SpatialMigrationPlatform.WindowsStandalone)
                return Unsupported(SpatialMigrationCapabilityReason.PlatformUnsupported, platform);
            try
            {
                if (string.IsNullOrEmpty(activeSavePath) || HasDotSegment(activeSavePath))
                    return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform);
                string suppliedPath = NormalizeWindowsSeparators(activeSavePath);
                if (!Path.IsPathFullyQualified(suppliedPath))
                    return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform);
                string path = Path.GetFullPath(suppliedPath);
                string directory = Path.GetDirectoryName(path);
                if (!string.Equals(NormalizeWindowsSeparators(path), suppliedPath,
                        StringComparison.OrdinalIgnoreCase) ||
                    path.Length > SpatialMigrationSidecarPaths.WindowsMaximumAbsolutePathCharacters)
                    return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform);
                if (!probe.IsPathContainedWithoutRedirection(directory, path))
                    return Unsupported(SpatialMigrationCapabilityReason.PathRedirected, platform);
                string reason = probe.ProbeSupportedVolume(directory);
                return reason == null
                    ? new SpatialMigrationActivationPreflight(true, SpatialMigrationCapabilityReason.Ready,
                        platform, fileSystem, path)
                    : Unsupported(reason, platform);
            }
            catch (ArgumentException) { return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform); }
            catch (NotSupportedException) { return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform); }
            catch (PathTooLongException) { return Unsupported(SpatialMigrationCapabilityReason.PathInvalid, platform); }
            catch (Exception) { return Unsupported(SpatialMigrationCapabilityReason.NativeProbeFailed, platform); }
        }

        private static SpatialMigrationActivationPreflight Unsupported(string reason,
            SpatialMigrationPlatform platform) => new SpatialMigrationActivationPreflight(false, reason,
                platform, null);

        private static string NormalizeWindowsSeparators(string path) => path
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);

        private static bool HasDotSegment(string path)
        {
            string[] segments = path.Split(new[] { '/', '\\' }, StringSplitOptions.None);
            for (int index = 0; index < segments.Length; index++)
                if (segments[index] == "." || segments[index] == "..") return true;
            return false;
        }
    }

    public interface IWindowsSpatialMigrationCapabilityProbe
    {
        bool IsPathContainedWithoutRedirection(string directoryPath, string path);
        string ProbeSupportedVolume(string directoryPath);
    }

    public sealed class WindowsSpatialMigrationFileSystem : IFineStoreFileSystem,
        IWindowsSpatialMigrationCapabilityProbe
    {
        // Another program, for example a virus scanner, can hold a file for a moment. The opener of a native save asks for
        // a few more tries. Without that, as in the normal game, the first refusal counts.
        private const int ErrorAccessDenied = 5, ErrorSharingViolation = 32, ErrorLockViolation = 33;
        private Patience patience;

        /// <summary>While this is open, an operation that Windows refuses is tried again. It remembers the last operation
        /// that was refused to the end.</summary>
        internal sealed class Patience : IDisposable
        {
            private readonly WindowsSpatialMigrationFileSystem files;
            internal readonly int Attempts, Milliseconds;
            internal Patience(WindowsSpatialMigrationFileSystem files, int attempts, int milliseconds)
            { this.files = files; Attempts = attempts; Milliseconds = milliseconds; }
            /// <summary>The operation, the file, the code of Windows and the time. Null when nothing was refused to the end.</summary>
            internal string Refusal { get; set; }
            internal int Retried { get; set; }
            public void Dispose() { if (ReferenceEquals(files.patience, this)) files.patience = null; }
        }

        internal Patience BePatient(int attempts, int milliseconds)
        {
            if (attempts < 1 || milliseconds < 0 || patience != null) throw new InvalidOperationException();
            return patience = new Patience(this, attempts, milliseconds);
        }

        /// <summary>One step on a file, how long it took and when it ended. Diagnostics.</summary>
        internal sealed class FileStep
        {
            internal readonly string Name;
            internal readonly double Milliseconds;
            internal readonly DateTime Ended;
            internal FileStep(string name, double milliseconds) { Name = name; Milliseconds = milliseconds; Ended = DateTime.UtcNow; }
            public override string ToString() => Name + ", " + Math.Round(Milliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " ms, until " + Ended.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " UTC";
        }

        private FileStep slowest;

        /// <summary>The longest step since the last call.</summary>
        internal FileStep TakeSlowestStep() => System.Threading.Interlocked.Exchange(ref slowest, null);

        private T Timed<T>(string operation, string path, Func<T> action)
        {
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            try { return action(); }
            finally
            {
                double took = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                if (!(System.Threading.Volatile.Read(ref slowest)?.Milliseconds >= took))
                    System.Threading.Volatile.Write(ref slowest, new FileStep(operation + " " + Path.GetFileName(path), took));
            }
        }

        // Tried again only while `untouched` proves that the refused operation has changed nothing.
        private T Patiently<T>(string operation, string path, Func<bool> untouched, Func<T> action)
        {
            var allowed = patience;
            for (int attempt = 1; ; attempt++)
            {
                try { return Timed(operation, path, action); }
                catch (Exception error) when (allowed != null && RefusalCode(error) != 0)
                {
                    if (attempt < allowed.Attempts && untouched())
                    {
                        allowed.Retried++;
                        System.Threading.Thread.Sleep(allowed.Milliseconds);
                        continue;
                    }
                    allowed.Refusal = operation + " " + Path.GetFileName(path) + ", Windows error " + RefusalCode(error) + ", " +
                        DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " UTC, " +
                        attempt + " tries";
                    throw;
                }
            }
        }

        /// <summary>Whether Windows refused the file. Any other error means that the file itself cannot be read.</summary>
        internal static bool IsRefusal(Exception error) => RefusalCode(error) != 0;

        private static int RefusalCode(Exception error)
        {
            int code = error is Win32Exception native ? native.NativeErrorCode :
                error is UnauthorizedAccessException ? ErrorAccessDenied :
                error is IOException && (error.HResult & 0xFFFF0000) == 0x80070000 ? error.HResult & 0xFFFF : 0;
            return code == ErrorAccessDenied || code == ErrorSharingViolation || code == ErrorLockViolation ? code : 0;
        }

        public void DeleteFile(string path) =>
            Patiently("delete", path, () => File.Exists(path), () => { File.Delete(path); return true; });

        public bool DirectoryExists(string path) => Directory.Exists(NormalizePath(path));

        // Root format revision 2, 7.7: Windows has no directory flush; the store directory is created once and
        // then probed like the save directory (contained, no reparse point, fixed NTFS volume).
        public void CreateDirectoryContained(string containingDirectory, string path)
        {
            string parent = NormalizePath(containingDirectory), child = NormalizePath(path);
            RequireDirectChild(parent, child);
            string reason = ProbeSupportedVolume(parent);
            if (reason != null) throw new IOException(reason);
            if (!Directory.Exists(child))
            {
                if (File.Exists(child)) throw new IOException();
                Directory.CreateDirectory(child);
            }
            if (!IsPathContainedWithoutRedirection(parent, child)) throw new IOException(SpatialMigrationCapabilityReason.PathRedirected);
            reason = ProbeSupportedVolume(child);
            if (reason != null) throw new IOException(reason);
        }

        // Root format revision 3, 5.2: refuses a non-empty directory or a reparse point.
        public void DeleteEmptyDirectoryContained(string containingDirectory, string path)
        {
            string parent = NormalizePath(containingDirectory), child = NormalizePath(path);
            RequireDirectChild(parent, child);
            if (!Directory.Exists(child) || (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0 ||
                !IsPathContainedWithoutRedirection(parent, child)) throw new IOException();
            using (IEnumerator<string> entries = Directory.EnumerateFileSystemEntries(child).GetEnumerator())
                if (entries.MoveNext()) throw new IOException();
            Directory.Delete(child, false);
            if (Directory.Exists(child)) throw new IOException();
        }

        // Root format revision 3, 3.4: the store session lock. FileShare.None makes a second open fail with a
        // sharing violation; the operating system releases the handle if the process ends.
        public IDisposable OpenExclusive(string path) =>
            new FileStream(NormalizePath(path), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        private static void RequireDirectChild(string parent, string child)
        {
            if (!string.Equals(Path.GetDirectoryName(child), parent.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new IOException();
        }
        private const uint GenericWrite = 0x40000000;
        private const uint DeleteAccess = 0x00010000;
        private const uint FileShareRead = 0x1;
        private const uint FileShareWrite = 0x2;
        private const uint FileShareDelete = 0x4;
        private const uint CreateNew = 1;
        private const uint OpenExisting = 3;
        private const uint FileAttributeNormal = 0x80;
        private const uint FileFlagWriteThrough = 0x80000000;
        private const uint DriveFixed = 3;
        private const int FileRenameInfo = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct FileRenameInfoLayout
        {
            public byte ReplaceIfExists;
            public IntPtr RootDirectory;
            public uint FileNameLength;
            public ushort FileName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        public bool Exists(string path) => File.Exists(path);
        public byte[] ReadAllBytes(string path) => Patiently("read", path, () => true, () => File.ReadAllBytes(path));

        public void WriteAllBytesDurable(string path, byte[] bytes) =>
            Patiently("write", path, () => !File.Exists(path), () => { WriteDurable(path, bytes); return true; });

        private static void WriteDurable(string path, byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            path = NormalizePath(path);
            using (SafeFileHandle handle = CreateFileW(path, GenericWrite, 0, IntPtr.Zero, CreateNew,
                FileAttributeNormal | FileFlagWriteThrough, IntPtr.Zero))
            {
                EnsureHandle(handle);
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = bytes.Length - offset;
                    if (!WriteFile(handle, bytes, count, out int written, IntPtr.Zero) || written <= 0)
                        ThrowLastWin32();
                    offset += written;
                    if (offset < bytes.Length)
                    {
                        byte[] remainder = new byte[bytes.Length - offset];
                        Buffer.BlockCopy(bytes, offset, remainder, 0, remainder.Length);
                        bytes = remainder; offset = 0;
                    }
                }
                if (!FlushFileBuffers(handle)) ThrowLastWin32();
            }
        }

        public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath) =>
            Patiently("replace", activePath, () => File.Exists(stagingPath), () => { Move(stagingPath, activePath, true); return true; });

        public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath) =>
            Patiently("move", destinationPath, () => File.Exists(sourcePath) && !File.Exists(destinationPath),
                () => { Move(sourcePath, destinationPath, false); return true; });

        public void FlushDirectory(string directoryPath)
        {
            // Windows has no documented POSIX-directory-fsync equivalent. Every mutation in this
            // implementation completes through a documented write-through operation; this method
            // revalidates that the boundary is still a supported, local, nonredirected NTFS directory.
            string reason = ProbeSupportedVolume(directoryPath);
            if (reason != null) throw new IOException(reason);
        }

        public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern,
            int maximumResults) => new RuntimeSpatialMigrationFileSystem().EnumerateFiles(
                directoryPath, searchPattern, maximumResults);

        public bool IsPathContainedWithoutRedirection(string directoryPath, string path)
        {
            string directory = NormalizePath(directoryPath);
            string candidate = NormalizePath(path);
            string prefix = directory.EndsWith("\\", StringComparison.Ordinal) ? directory : directory + "\\";
            if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            for (string current = candidate; !string.Equals(current, directory,
                StringComparison.OrdinalIgnoreCase); current = Path.GetDirectoryName(current))
            {
                if (string.IsNullOrEmpty(current)) return false;
                if ((File.Exists(current) || Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
            }
            return Directory.Exists(directory) &&
                (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0;
        }

        public string ProbeSupportedVolume(string directoryPath)
        {
            string directory = NormalizePath(directoryPath);
            if (!Directory.Exists(directory) ||
                (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                return SpatialMigrationCapabilityReason.PathRedirected;
            var volumePath = new System.Text.StringBuilder(SpatialMigrationSidecarPaths.WindowsMaximumAbsolutePathCharacters + 1);
            if (!GetVolumePathNameW(directory, volumePath, volumePath.Capacity))
                return SpatialMigrationCapabilityReason.NativeProbeFailed;
            string actualRoot = Path.GetFullPath(volumePath.ToString());
            string lexicalRoot = Path.GetFullPath(Path.GetPathRoot(directory));
            if (!string.Equals(actualRoot, lexicalRoot, StringComparison.OrdinalIgnoreCase))
                return SpatialMigrationCapabilityReason.PathRedirected;
            if (!HasNoReparsePoint(directory, actualRoot))
                return SpatialMigrationCapabilityReason.PathRedirected;
            if (GetDriveTypeW(actualRoot) != DriveFixed)
                return SpatialMigrationCapabilityReason.VolumeUnsupported;
            var fileSystemName = new System.Text.StringBuilder(32);
            if (!GetVolumeInformationW(actualRoot, null, 0, out _, out _, out _, fileSystemName,
                fileSystemName.Capacity)) return SpatialMigrationCapabilityReason.NativeProbeFailed;
            return string.Equals(fileSystemName.ToString(), "NTFS", StringComparison.OrdinalIgnoreCase)
                ? null : SpatialMigrationCapabilityReason.VolumeUnsupported;
        }

        private static bool HasNoReparsePoint(string directory, string volumeRoot)
        {
            for (string current = directory;; current = Path.GetDirectoryName(current))
            {
                if (string.IsNullOrEmpty(current) || !Directory.Exists(current) ||
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                if (string.Equals(current.TrimEnd('\\'), volumeRoot.TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        private static void Move(string sourcePath, string destinationPath, bool replace)
        {
            sourcePath = NormalizePath(sourcePath); destinationPath = NormalizePath(destinationPath);
            if (!string.Equals(Path.GetDirectoryName(sourcePath), Path.GetDirectoryName(destinationPath),
                StringComparison.OrdinalIgnoreCase)) throw new IOException();
            IntPtr renameInfo = IntPtr.Zero;
            using (SafeFileHandle handle = CreateFileW(sourcePath, DeleteAccess | GenericWrite,
                FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting,
                FileAttributeNormal | FileFlagWriteThrough, IntPtr.Zero))
            {
                EnsureHandle(handle);
                try
                {
                    ByHandleFileInformation sourceIdentity = ReadIdentity(handle);
                    renameInfo = AllocateRenameInfo(destinationPath, replace, out int allocationSize);
                    if (!SetFileInformationByHandle(handle, FileRenameInfo, renameInfo,
                        (uint)allocationSize)) ThrowLastWin32();
                    if (!FlushFileBuffers(handle)) ThrowLastWin32();
                    using (SafeFileHandle destinationHandle = CreateFileW(destinationPath, 0,
                        FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting,
                        FileAttributeNormal, IntPtr.Zero))
                    {
                        EnsureHandle(destinationHandle);
                        ByHandleFileInformation destinationIdentity = ReadIdentity(destinationHandle);
                        if (!SameIdentity(sourceIdentity, destinationIdentity)) throw new IOException();
                    }
                }
                finally
                {
                    if (renameInfo != IntPtr.Zero) Marshal.FreeHGlobal(renameInfo);
                }
            }
            if (File.Exists(sourcePath) || !File.Exists(destinationPath)) throw new IOException();
        }

        private static IntPtr AllocateRenameInfo(string destinationPath, bool replace, out int allocationSize)
        {
            byte[] destinationBytes = System.Text.Encoding.Unicode.GetBytes(destinationPath);
            int fileNameOffset = Marshal.OffsetOf<FileRenameInfoLayout>(nameof(FileRenameInfoLayout.FileName)).ToInt32();
            int requiredCharactersEnd = checked(fileNameOffset + destinationBytes.Length + sizeof(ushort));
            allocationSize = Math.Max(Marshal.SizeOf<FileRenameInfoLayout>(), requiredCharactersEnd);
            IntPtr renameInfo = Marshal.AllocHGlobal(allocationSize);
            try
            {
                for (int index = 0; index < allocationSize; index++) Marshal.WriteByte(renameInfo, index, 0);
                Marshal.WriteByte(renameInfo,
                    Marshal.OffsetOf<FileRenameInfoLayout>(nameof(FileRenameInfoLayout.ReplaceIfExists)).ToInt32(),
                    replace ? (byte)1 : (byte)0);
                Marshal.WriteIntPtr(renameInfo,
                    Marshal.OffsetOf<FileRenameInfoLayout>(nameof(FileRenameInfoLayout.RootDirectory)).ToInt32(),
                    IntPtr.Zero);
                Marshal.WriteInt32(renameInfo,
                    Marshal.OffsetOf<FileRenameInfoLayout>(nameof(FileRenameInfoLayout.FileNameLength)).ToInt32(),
                    destinationBytes.Length);
                Marshal.Copy(destinationBytes, 0, IntPtr.Add(renameInfo, fileNameOffset), destinationBytes.Length);
                return renameInfo;
            }
            catch
            {
                Marshal.FreeHGlobal(renameInfo);
                throw;
            }
        }

        private static ByHandleFileInformation ReadIdentity(SafeFileHandle handle)
        {
            if (!GetFileInformationByHandle(handle, out ByHandleFileInformation information)) ThrowLastWin32();
            return information;
        }

        private static bool SameIdentity(ByHandleFileInformation left, ByHandleFileInformation right) =>
            left.VolumeSerialNumber == right.VolumeSerialNumber &&
            left.FileIndexHigh == right.FileIndexHigh && left.FileIndexLow == right.FileIndexLow;

        private static string NormalizePath(string path)
        {
            string normalized = Path.GetFullPath(path);
            if (normalized.Length > SpatialMigrationSidecarPaths.WindowsMaximumAbsolutePathCharacters)
                throw new PathTooLongException();
            return normalized;
        }

        private static void EnsureHandle(SafeFileHandle handle)
        { if (handle == null || handle.IsInvalid || handle.IsClosed) ThrowLastWin32(); }
        private static void ThrowLastWin32() => throw new Win32Exception(Marshal.GetLastWin32Error());

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share,
            IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(SafeFileHandle file, byte[] buffer, int bytes,
            out int written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(SafeFileHandle file);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass,
            IntPtr fileInformation, uint bufferSize);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file,
            out ByHandleFileInformation fileInformation);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetDriveTypeW(string root);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumePathNameW(string fileName,
            System.Text.StringBuilder volumePathName, int bufferLength);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeInformationW(string root, System.Text.StringBuilder volume,
            int volumeLength, out uint serial, out uint maximumComponentLength, out uint flags,
            System.Text.StringBuilder fileSystemName, int fileSystemNameLength);
    }
}
