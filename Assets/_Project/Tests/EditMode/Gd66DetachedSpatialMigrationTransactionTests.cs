#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public sealed class Gd66DetachedSpatialMigrationTransactionTests
    {
        internal static PreparedFixture PrepareStart(string primary = null, string root = null,
            DetachedWholeSaveLimits? wholeSaveLimits = null, CanonicalSpatialSerializationLimits? serializationLimits = null)
        {
            const string folder = "Assets/_Project/Data/Production/DungeonSpatial/";
            TextAsset limitAsset = Asset(folder + "validation_limits.json");
            SpatialContentValidationWorkloadLimits contentLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(limitAsset).Limits;
            ProductionSpatialContentSnapshot production = ProductionSpatialContentLoader.Load(
                Asset(folder + "content_manifest.json"), Asset(folder + "dungeon_spatial_content.json"),
                new[] { Asset(folder + "string_table_en.json") }, limitAsset).Value;
            SpatialLayoutCompatibilityResult compatibility = SpatialLayoutCompatibilityProfiles.ParseAndValidate(
                Asset(SpatialLayoutCompatibilityProfiles.ProductionPath), production, contentLimits);
            Assert.That(compatibility.Success, Is.True, string.Join(",", compatibility.Diagnostics));
            RunSimulationConfig legacy = JsonUtility.FromJson<RunSimulationConfig>(
                Asset("Assets/_Project/Data/Bootstrap/run_simulation_config.json").text);
            return new PreparedFixture(production, compatibility.Value, LegacyGameplayConfigurationContract.SerializeCanonical(legacy),
                serializationLimits ?? new CanonicalSpatialSerializationLimits(
                    new SpatialSerializedInputLimits(1000000, 100000, 10000, 100000, 100),
                    new CanonicalSpatialSaveWorkloadLimits(10000, 10000)),
                wholeSaveLimits ?? WholeLimits(), PhaseFourTestSupport.FrozenStart(primary, root));
        }

        private static RawLegacyBlankFloorContract BlankFloor() => new RawLegacyBlankFloorContract(1,
            Enumerable.Range(0, 4).Select(index => new RawLegacyBlankFloorNodeContract(
                0, index, "slot." + index, "", "", 0)), true, true,
            new[] { "Nodes", "NextRevision" },
            new[] { "FloorIndex", "NodeIndex", "SlotId", "CategoryId", "OptionId", "Revision" });

        private static RawSavePayloadClassificationLimits RawLimits() =>
            new RawSavePayloadClassificationLimits(100000, 32, 100, 100, 10000, 500000);
        internal static RawLegacyBlankFloorContract BlankFloorForCoordinator => BlankFloor();
        internal static RawSavePayloadClassificationLimits RawLimitsForCoordinator => RawLimits();
        private static DetachedWholeSaveLimits WholeLimits() =>
            new DetachedWholeSaveLimits(1000000, 100000, 1000, 100000);

        private static TextAsset Asset(string path)
        { TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path); Assert.That(asset, Is.Not.Null, path); return asset; }

        internal sealed class PreparedFixture
        {
            internal PreparedFixture(ProductionSpatialContentSnapshot production,
                SpatialLayoutCompatibilitySnapshot compatibility, byte[] legacyBytes,
                CanonicalSpatialSerializationLimits limits, DetachedWholeSaveLimits wholeLimits, byte[] frozenSixteen)
            { Production = production; Compatibility = compatibility; LegacyBytes = legacyBytes; Limits = limits;
              WholeLimits = wholeLimits; FrozenSixteen = frozenSixteen; }
            internal ProductionSpatialContentSnapshot Production { get; }
            internal SpatialLayoutCompatibilitySnapshot Compatibility { get; }
            internal byte[] LegacyBytes { get; }
            internal CanonicalSpatialSerializationLimits Limits { get; }
            internal DetachedWholeSaveLimits WholeLimits { get; }
            internal byte[] FrozenSixteen { get; }
        }

        public enum OperationType { Exists, Read, Write, Replace, Move, Flush, Enumerate, Containment, Delete }

        internal sealed class FileOperation
        {
            internal FileOperation(OperationType type, int index, params string[] paths)
            { Type = type; Index = index; Paths = paths; }
            internal OperationType Type { get; }
            internal int Index { get; }
            internal string[] Paths { get; }
            internal bool MutationCompleted { get; private set; }
            internal bool FailedAfterMutation { get; private set; }
            internal void MarkMutationCompleted() { MutationCompleted = true; }
            internal void MarkFailedAfterMutation() { FailedAfterMutation = true; }
        }

        internal sealed class DeterministicFileSystem : ISpatialMigrationFileSystem
        {
            private static readonly StringComparer PathComparer = Path.DirectorySeparatorChar == '\\'
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            private readonly Dictionary<string, byte[]> files =
                new Dictionary<string, byte[]>(PathComparer);
            private readonly Dictionary<OperationType, int> counts = new Dictionary<OperationType, int>();
            private readonly List<FileOperation> operations = new List<FileOperation>();
            private readonly Dictionary<OperationType, int> targetedCounts = new Dictionary<OperationType, int>();
            private OperationType? failureType;
            private int failureIndex;
            private OperationType? secondFailureType;
            private int secondFailureIndex;
            private bool failureAfterMutation;
            private Predicate<string[]> failurePathPredicate;
            private FileOperation failedOperation;
            private int failedTargetOccurrence;
            private int partialWriteByteCount = -1;
            private Predicate<string> partialWritePathPredicate;
            private readonly Dictionary<string, Queue<byte[]>> readSubstitutions =
                new Dictionary<string, Queue<byte[]>>(PathComparer);
            internal DeterministicFileSystem(OperationType? failureType = null, int failureIndex = 0)
            { this.failureType = failureType; this.failureIndex = failureIndex; }
            internal void DisableFailure()
            {
                failureType = null; failureIndex = 0; failureAfterMutation = false; failurePathPredicate = null; failedOperation = null; failedTargetOccurrence = 0; targetedCounts.Clear();
                secondFailureType = null; secondFailureIndex = 0;
            }
            internal void EnableFailure(OperationType type, int index)
            {
                failureType = type; failureIndex = index; failureAfterMutation = false;
                secondFailureType = null; secondFailureIndex = 0; failurePathPredicate = null; targetedCounts.Clear();
            }
            internal void EnableFailureAfterMutation(OperationType type, int index)
            {
                failureType = type; failureIndex = index; failureAfterMutation = true;
                secondFailureType = null; secondFailureIndex = 0; failurePathPredicate = null; targetedCounts.Clear();
            }
            internal void EnablePartialWriteFailure(int byteCount, Predicate<string> pathPredicate = null)
            { partialWriteByteCount = Math.Max(0, byteCount); partialWritePathPredicate = pathPredicate; }
            internal void EnableTargetedFailure(OperationType type, Predicate<string[]> pathPredicate, int occurrence, bool afterMutation)
            {
                failureType = type; failureIndex = occurrence; failureAfterMutation = afterMutation;
                failurePathPredicate = pathPredicate; failedOperation = null; failedTargetOccurrence = 0; targetedCounts.Clear();
                secondFailureType = null; secondFailureIndex = 0;
            }
            internal FileOperation FailedOperation => failedOperation;
            internal int FailedTargetOccurrence => failedTargetOccurrence;
            internal void EnableFailureSequence(OperationType firstType, int firstIndex,
                OperationType secondType, int secondIndex)
            {
                failureType = firstType; failureIndex = firstIndex;
                secondFailureType = secondType; secondFailureIndex = secondIndex;
            }
            internal void Seed(string path, byte[] bytes) { files[Normalize(path)] = (byte[])bytes.Clone(); }
            internal void RemoveSeededEvidence(string path) { files.Remove(Normalize(path)); }
            internal IEnumerable<string> Paths => files.Keys.OrderBy(value => value, PathComparer).ToArray();
            internal IEnumerable<FileOperation> Operations => operations.ToArray();
            public bool Exists(string path)
            { path = Normalize(path); Record(OperationType.Exists, path); return files.ContainsKey(path); }
            public byte[] ReadAllBytes(string path)
            {
                path = Normalize(path); Record(OperationType.Read, path);
                if (readSubstitutions.TryGetValue(path, out Queue<byte[]> queue) && queue.Count != 0)
                    return queue.Dequeue();
                if (!files.ContainsKey(path)) throw new FileNotFoundException("File not found.", path);
                return (byte[])files[path].Clone();
            }
            public void WriteAllBytesDurable(string path, byte[] bytes)
            {
                path = Normalize(path); Record(OperationType.Write, path);
                if (partialWriteByteCount >= 0 && (partialWritePathPredicate == null || partialWritePathPredicate(path)))
                {
                    int count = Math.Min(partialWriteByteCount, bytes?.Length ?? 0);
                    files.Add(path, (bytes ?? Array.Empty<byte>()).Take(count).ToArray());
                    partialWriteByteCount = -1; MarkMutation(OperationType.Write);
                    throw new IOException("partial durable write");
                }
                files.Add(path, (byte[])bytes.Clone()); MarkMutation(OperationType.Write); FailAfter(OperationType.Write);
            }
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath)
            {
                stagingPath = Normalize(stagingPath); activePath = Normalize(activePath);
                Record(OperationType.Replace, stagingPath, activePath); SameDirectory(stagingPath, activePath);
                files[activePath] = (byte[])files[stagingPath].Clone(); files.Remove(stagingPath);
                MarkMutation(OperationType.Replace); FailAfter(OperationType.Replace);
            }
            public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath)
            {
                sourcePath = Normalize(sourcePath); destinationPath = Normalize(destinationPath);
                Record(OperationType.Move, sourcePath, destinationPath); SameDirectory(sourcePath, destinationPath);
                files.Add(destinationPath, (byte[])files[sourcePath].Clone()); files.Remove(sourcePath);
                MarkMutation(OperationType.Move); FailAfter(OperationType.Move);
            }
            public void DeleteFile(string path)
            {
                path = Normalize(path); Record(OperationType.Delete, path);
                files.Remove(path); MarkMutation(OperationType.Delete); FailAfter(OperationType.Delete);
            }
            public void FlushDirectory(string directoryPath)
            { directoryPath = Normalize(directoryPath); Record(OperationType.Flush, directoryPath); }
            public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern,
                int maximumResults)
            {
                directoryPath = Normalize(directoryPath); Record(OperationType.Enumerate, directoryPath);
                int wildcard = searchPattern.IndexOf('*');
                string prefix = wildcard < 0 ? searchPattern : searchPattern.Substring(0, wildcard);
                string suffix = wildcard < 0 ? "" : searchPattern.Substring(wildcard + 1);
                string[] matches = files.Keys.Where(path => PathComparer.Equals(Path.GetDirectoryName(path), directoryPath) &&
                    Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal) &&
                    Path.GetFileName(path).EndsWith(suffix, StringComparison.Ordinal))
                    .OrderBy(value => value, PathComparer).ToArray();
                if (matches.Length > maximumResults) throw new IOException("enumeration limit");
                return matches;
            }
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path)
            {
                directoryPath = Normalize(directoryPath); path = Normalize(path);
                Record(OperationType.Containment, directoryPath, path);
                string prefix = directoryPath.EndsWith(Path.DirectorySeparatorChar.ToString(),
                    StringComparison.Ordinal) ? directoryPath : directoryPath + Path.DirectorySeparatorChar;
                return path.StartsWith(prefix, Path.DirectorySeparatorChar == '\\' ?
                    StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            }
            private static string Normalize(string path) => Path.GetFullPath(path);
            private static void SameDirectory(string left, string right)
            { if (!PathComparer.Equals(Path.GetDirectoryName(left), Path.GetDirectoryName(right))) throw new IOException("cross-directory"); }
            private void Record(OperationType type, params string[] paths)
            {
                int index = counts.TryGetValue(type, out int previous) ? previous + 1 : 1;
                counts[type] = index;
                var operation = new FileOperation(type, index, paths);
                operations.Add(operation);
                bool pathMatches = failureType == type &&
                    (failurePathPredicate == null || failurePathPredicate(paths));
                int targetedIndex = 0;
                if (pathMatches)
                {
                    targetedIndex = targetedCounts.TryGetValue(type, out int targetedPrevious) ? targetedPrevious + 1 : 1;
                    targetedCounts[type] = targetedIndex;
                }
                if (!failureAfterMutation && failureType == type && pathMatches &&
                    (failureIndex < 0 || failureIndex == targetedIndex))
                { failedOperation = operation; failedTargetOccurrence = targetedIndex; throw new IOException(type + "#" + targetedIndex); }
                if (secondFailureType == type && (secondFailureIndex < 0 || secondFailureIndex == index))
                { failedOperation = operation; failedTargetOccurrence = index; throw new IOException(type + "#" + index); }
            }
            private void MarkMutation(OperationType type)
            {
                for (int index = operations.Count - 1; index >= 0; index--)
                    if (operations[index].Type == type) { operations[index].MarkMutationCompleted(); return; }
            }
            private void FailAfter(OperationType type)
            {
                if (!failureAfterMutation || failureType != type) return;
                FileOperation operation = operations.LastOrDefault(value => value.Type == type);
                if (operation == null) return;
                bool pathMatches = failurePathPredicate == null || failurePathPredicate(operation.Paths);
                int targetedIndex = targetedCounts.TryGetValue(type, out int value) ? value : operation.Index;
                if (pathMatches && (failureIndex < 0 || failureIndex == targetedIndex))
                { operation.MarkFailedAfterMutation(); failedOperation = operation; failedTargetOccurrence = targetedIndex; throw new IOException(type + "#" + targetedIndex + " after"); }
            }
        }
    }
}
#endif
