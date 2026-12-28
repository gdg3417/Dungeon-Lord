using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public readonly struct CanonicalSpatialSerializationLimits
    {
        public CanonicalSpatialSerializationLimits(SpatialSerializedInputLimits serialized,
            CanonicalSpatialSaveWorkloadLimits spatial, SaveSpatialMigrationLimitsProfile historical = null,
            int historicalBoundary = 14, bool includeHistoricalBoundary = false)
        { Serialized = serialized; Spatial = spatial; Historical = historical; HistoricalBoundary = historicalBoundary;
          IncludeHistoricalBoundary = includeHistoricalBoundary; }

        public SpatialSerializedInputLimits Serialized { get; }
        public CanonicalSpatialSaveWorkloadLimits Spatial { get; }
        internal CanonicalSpatialSerializationLimits WithExactNumbers() => new CanonicalSpatialSerializationLimits(
            Serialized.WithExactNumbers(), Spatial, Historical, HistoricalBoundary, IncludeHistoricalBoundary);
        internal CanonicalSpatialSerializationLimits WithContent(int nodes, int records) => new CanonicalSpatialSerializationLimits(
            new SpatialSerializedInputLimits(Serialized.MaximumInputBytes, nodes, records, Serialized.MaximumStringCharacters,
                Serialized.MaximumDiagnostics), Spatial, Historical, HistoricalBoundary, IncludeHistoricalBoundary);
        internal SaveSpatialMigrationLimitsProfile Historical { get; }
        private int HistoricalBoundary { get; }
        private bool IncludeHistoricalBoundary { get; }
        internal CanonicalSpatialSerializationLimits ForSchema(int schema) =>
            Historical != null && (schema < HistoricalBoundary || IncludeHistoricalBoundary && schema == HistoricalBoundary)
                ? Historical.Canonical.ForSchema(schema) : this;
        public bool IsValid => Serialized.IsValid && Spatial.IsValid;
    }

    public static class CanonicalSpatialSaveSerializer
    {
        internal sealed class SerializedMembers
        {
            internal SerializedMembers(byte[] authority, byte[] floors, byte[] lifecycleAndOwnership)
            { Authority = authority; Floors = floors; LifecycleAndOwnership = lifecycleAndOwnership; }
            internal byte[] Authority { get; }
            internal byte[] Floors { get; }
            internal byte[] LifecycleAndOwnership { get; }
        }
        private static readonly Dictionary<Type, string[]> Fields = new Dictionary<Type, string[]>
        {
            { typeof(DetachedCanonicalSpatialSaveState), new[] { "Authority", "Floors", "LifecycleAndOwnership" } },
            { typeof(CanonicalSpatialAuthorityMarker), new[] { "CanonicalLayoutContractVersion", "CreationKind", "MigrationTransactionId", "MigrationDescriptorFingerprint" } },
            { typeof(SavedSpatialFloor), new[] { "FloorInstanceId", "FloorDefinitionId", "FloorIndex", "ActivationState", "Layout", "FixedStructures", "RoomContents" } },
            { typeof(FloorSpatialLayout), new[] { "FloorId", "Rooms", "Nodes", "Edges" } },
            { typeof(RoomSpatialInstance), new[] { "RoomInstanceId", "RoomDefinitionId", "FloorId", "Anchor", "Orientation" } },
            { typeof(TileCoordinate), new[] { "X", "Y" } },
            { typeof(FloorRouteNode), new[] { "NodeId", "FloorId", "Kind", "RoomInstanceId" } },
            { typeof(FloorRouteEdge), new[] { "EdgeId", "CorridorDefinitionId", "FloorId", "SourceNodeId", "DestinationNodeId", "Footprint", "Classification", "OptionalBranchId", "ConnectionKind", "AuthoredGeometry" } },
            { typeof(AuthoredRouteGeometry), new[] { "SourcePointId", "DestinationPointId", "Passage" } },
            { typeof(ResolvedTileFootprint), new[] { "OccupiedTiles" } },
            { typeof(SavedFixedSpatialStructure), new[] { "FixedStructureInstanceId", "FixedStructureDefinitionId", "FloorInstanceId", "Anchor", "Orientation", "Kind" } },
            { typeof(FloorRoomContentState), new[] { "Assignments", "RoomSemantics", "NextSequence" } },
            { typeof(RoomContentAssignment), new[] { "AssignmentId", "RoomInstanceId", "CategoryId", "OptionId", "Sequence", "RoomLocalPosition" } },
            { typeof(CanonicalRoomSemantics), new[] { "RoomInstanceId", "LegacyRoomOriginKind" } },
            { typeof(StructuralLifecycleAndOwnershipState), new[] { "Floors", "ReturnedContents" } },
            { typeof(FloorStructuralIdentityLifecycle), new[] { "FloorInstanceId", "NextNativeRoomOrdinal", "NextNativeEdgeOrdinal" } },
            { typeof(ReturnedStructuralContent), new[] { "AssignmentId", "CategoryId", "OptionId", "Sequence", "RemovalDisposition" } }
        };
        private static readonly string[] FrozenFloorFields =
            { "FloorInstanceId", "FloorDefinitionId", "FloorIndex", "Layout", "FixedStructures", "RoomContents" };
        private static readonly string[] FrozenRoomContentAssignmentFields =
            { "AssignmentId", "RoomInstanceId", "CategoryId", "OptionId", "Sequence" };

        private static readonly string[] FrozenEdgeFields =
            { "EdgeId", "CorridorDefinitionId", "FloorId", "SourceNodeId", "DestinationNodeId", "Footprint",
              "Classification", "OptionalBranchId", "ConnectionKind" };

        private static string[] FieldsFor(Type type, int schemaVersion)
        {
            if (type == typeof(FloorRouteEdge) && !CanonicalSaveSchemaVersions.HasAuthoredRoutes(schemaVersion))
                return FrozenEdgeFields;
            if (type == typeof(SavedSpatialFloor) &&
                schemaVersion < CanonicalSaveSchemaVersions.FloorActivationIntroduction)
                return FrozenFloorFields;
            if (type == typeof(RoomContentAssignment) &&
                schemaVersion < CanonicalSaveSchemaVersions.RoomContentPositionIntroduction)
                return FrozenRoomContentAssignmentFields;
            return Fields[type];
        }

        public static SpatialContractResult<byte[]> Serialize(DetachedCanonicalSpatialSaveState source,
            CanonicalSpatialSerializationLimits limits) =>
            SerializeForSchema(source, limits, CanonicalSaveSchemaVersions.CurrentWritableTarget);

        internal static SpatialContractResult<byte[]> SerializeForSchema(DetachedCanonicalSpatialSaveState source,
            CanonicalSpatialSerializationLimits limits, int schemaVersion)
        {
            limits = limits.ForSchema(schemaVersion);
            var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
            if (!limits.IsValid)
            { issues.Add(SpatialContractIssue.InvalidLimits); return Result<byte[]>(null, issues); }

            try
            {
                ValidateAuthority(source == null ? null : source.Authority, issues);
                if (issues.Count != 0) return Result<byte[]>(null, issues);
                DetachedCanonicalSpatialSaveState canonical;
                if (!CanonicalSpatialSaveContracts.TryCanonicalize(source, limits.Spatial, out canonical))
                { issues.Add(SpatialContractIssue.StructuralValidationFailed); return Result<byte[]>(null, issues); }
                NormalizeNativeAuthorityForCanonicalBytes(canonical.Authority);
                if (!ValidateForSchema(canonical, limits, true, schemaVersion).IsValid)
                { issues.Add(SpatialContractIssue.StructuralValidationFailed); return Result<byte[]>(null, issues); }
                if (!DeclaredFieldsMatchSerializableFields())
                { issues.Add(SpatialContractIssue.InvalidField); return Result<byte[]>(null, issues); }

                var writer = new ContractJsonWriter(limits.Serialized);
                Write(writer, canonical, typeof(DetachedCanonicalSpatialSaveState), schemaVersion);
                return Result(writer.Finish(), issues);
            }
            catch (ContractJsonBudgetException failure)
            { issues.Add(failure.Issue); return Result<byte[]>(null, issues); }
            catch
            { issues.Add(SpatialContractIssue.InvalidField); return Result<byte[]>(null, issues); }
        }

        internal static SpatialContractResult<SerializedMembers> SerializeMembers(
            DetachedCanonicalSpatialSaveState source, CanonicalSpatialSerializationLimits limits,
            int schemaVersion = CanonicalSaveSchemaVersions.CurrentWritableTarget)
        {
            limits = limits.ForSchema(schemaVersion);
            SpatialContractResult<byte[]> complete = SerializeForSchema(source, limits, schemaVersion);
            if (!complete.IsValid)
                return new SpatialContractResult<SerializedMembers>(null, complete.Issues);
            try
            {
                DetachedCanonicalSpatialSaveState canonical;
                if (!CanonicalSpatialSaveContracts.TryCanonicalize(source, limits.Spatial, out canonical))
                    return new SpatialContractResult<SerializedMembers>(null,
                        new[] { SpatialContractIssue.StructuralValidationFailed });
                // Match full serialization after detached clones turn native null strings into empty strings.
                NormalizeNativeAuthorityForCanonicalBytes(canonical.Authority);
                var authorityWriter = new ContractJsonWriter(limits.Serialized);
                Write(authorityWriter, canonical.Authority, typeof(CanonicalSpatialAuthorityMarker), schemaVersion);
                var floorsWriter = new ContractJsonWriter(limits.Serialized);
                Write(floorsWriter, canonical.Floors, typeof(SavedSpatialFloor[]), schemaVersion);
                var lifecycleWriter = new ContractJsonWriter(limits.Serialized);
                Write(lifecycleWriter, canonical.LifecycleAndOwnership,
                    typeof(StructuralLifecycleAndOwnershipState), schemaVersion);
                return new SpatialContractResult<SerializedMembers>(
                    new SerializedMembers(authorityWriter.Finish(), floorsWriter.Finish(),
                        lifecycleWriter.Finish()),
                    Array.Empty<SpatialContractIssue>());
            }
            catch (ContractJsonBudgetException failure)
            {
                return new SpatialContractResult<SerializedMembers>(null, new[] { failure.Issue });
            }
            catch
            {
                return new SpatialContractResult<SerializedMembers>(null,
                    new[] { SpatialContractIssue.InvalidField });
            }
        }

        // Floor knowledge hashes preserve the frozen edge representation when a
        // route has no authored geometry. An authored passage remains in the hash.
        internal static void OmitUnspecifiedRouteGeometry(ContractJsonNode floor)
        {
            var layout = floor.Fields.Single(field => field.Key == nameof(SavedSpatialFloor.Layout)).Value;
            var edges = layout.Fields.Single(field => field.Key == nameof(FloorSpatialLayout.Edges)).Value;
            foreach (var edge in edges.Items)
                edge.Fields.RemoveAll(field => field.Key == nameof(FloorRouteEdge.AuthoredGeometry) &&
                    field.Value.Kind == ContractJsonKind.Null);
        }

        internal static SpatialContractResult<SerializedMembers> SerializeFrozenSchemaSevenMembers(
            DetachedCanonicalSpatialSaveState source, CanonicalSpatialSerializationLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
            try
            {
                ValidateAuthority(source?.Authority, issues);
                if (!limits.IsValid || issues.Count != 0 || !DeclaredFieldsMatchSerializableFields() ||
                    !CanonicalSpatialSaveContracts.TryCanonicalizeFrozenSchemaSeven(source,
                        limits.Spatial, out DetachedCanonicalSpatialSaveState canonical) ||
                    !CanonicalSpatialSaveContracts.ValidateFrozenSchemaSeven(canonical,
                        limits.Spatial, true).IsValid)
                    return new SpatialContractResult<SerializedMembers>(null,
                        new[] { SpatialContractIssue.StructuralValidationFailed });
                var authorityWriter = new ContractJsonWriter(limits.Serialized);
                Write(authorityWriter, canonical.Authority, typeof(CanonicalSpatialAuthorityMarker), 7);
                var floorsWriter = new ContractJsonWriter(limits.Serialized);
                Write(floorsWriter, canonical.Floors, typeof(SavedSpatialFloor[]), 7);
                return new SpatialContractResult<SerializedMembers>(new SerializedMembers(
                    authorityWriter.Finish(), floorsWriter.Finish(), null),
                    Array.Empty<SpatialContractIssue>());
            }
            catch { return new SpatialContractResult<SerializedMembers>(null,
                new[] { SpatialContractIssue.StructuralValidationFailed }); }
        }

        public static SpatialContractResult<DetachedCanonicalSpatialSaveState> Parse(byte[] bytes,
            CanonicalSpatialSerializationLimits limits) => ParseCore(bytes, limits, true,
                CanonicalSaveSchemaVersions.CurrentWritableTarget);

        internal static SpatialContractResult<DetachedCanonicalSpatialSaveState> ParseFrozenSchemaSeven(
            byte[] bytes, CanonicalSpatialSerializationLimits limits) => ParseCore(bytes, limits, false, 7);

        internal static SpatialContractResult<DetachedCanonicalSpatialSaveState> ParseFrozenWithLifecycle(
            byte[] bytes, CanonicalSpatialSerializationLimits limits, int schemaVersion) =>
            ParseCore(bytes, limits, true, schemaVersion);

        private static SpatialContractResult<DetachedCanonicalSpatialSaveState> ParseCore(byte[] bytes,
            CanonicalSpatialSerializationLimits limits, bool includeLifecycle, int schemaVersion)
        {
            limits = limits.ForSchema(schemaVersion);
            var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
            if (!limits.IsValid)
            { issues.Add(SpatialContractIssue.InvalidLimits); return Result<DetachedCanonicalSpatialSaveState>(null, issues); }

            try
            {
                ContractJsonNode root;
                if (!ContractJson.TryParse(bytes, limits.Serialized, issues, out root))
                    return Result<DetachedCanonicalSpatialSaveState>(null, issues);
                if (!DeclaredFieldsMatchSerializableFields())
                { issues.Add(SpatialContractIssue.InvalidField); return Result<DetachedCanonicalSpatialSaveState>(null, issues); }
                ValidateNode(root, typeof(DetachedCanonicalSpatialSaveState), null, null, issues, schemaVersion);
                if (issues.Count != 0) return Result<DetachedCanonicalSpatialSaveState>(null, issues);

                object materialized;
                if (!TryMaterialize(root, typeof(DetachedCanonicalSpatialSaveState), issues, schemaVersion, out materialized))
                    return Result<DetachedCanonicalSpatialSaveState>(null, issues);
                var value = (DetachedCanonicalSpatialSaveState)materialized;
                ValidateAuthority(value == null ? null : value.Authority, issues);
                if (issues.Count == 0) NormalizeNativeAuthorityForCanonicalBytes(value == null ? null : value.Authority);
                CanonicalSpatialSaveValidationResult validation = !includeLifecycle
                    ? CanonicalSpatialSaveContracts.ValidateFrozenSchemaSeven(value, limits.Spatial, true)
                    : ValidateForSchema(value, limits, true, schemaVersion);
                if (issues.Count == 0 && !validation.IsValid)
                    issues.Add(SpatialContractIssue.StructuralValidationFailed);
                if (issues.Count == 0 && includeLifecycle)
                {
                    SpatialContractResult<byte[]> again = SerializeForSchema(value, limits, schemaVersion);
                    if (!again.IsValid || !BytesEqual(bytes, again.Value)) issues.Add(SpatialContractIssue.NonCanonicalBytes);
                }
                return Result(issues.Count == 0 ? value : null, issues);
            }
            catch
            { issues.Add(SpatialContractIssue.MalformedJson); return Result<DetachedCanonicalSpatialSaveState>(null, issues); }
        }

        private static CanonicalSpatialSaveValidationResult ValidateForSchema(
            DetachedCanonicalSpatialSaveState state, CanonicalSpatialSerializationLimits limits,
            bool ordered, int schemaVersion) => CanonicalSpatialSaveContracts.ValidateForSchema(state,
                limits.Spatial, schemaVersion, ordered);

        public static bool DeclaredFieldsMatchSerializableFields()
        {
            foreach (KeyValuePair<Type, string[]> pair in Fields)
            {
                string[] actual = pair.Key.GetFields(BindingFlags.Instance | BindingFlags.Public)
                    .Select(field => field.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                string[] declared = pair.Value.OrderBy(name => name, StringComparer.Ordinal).ToArray();
                if (!actual.SequenceEqual(declared)) return false;
            }
            // Historical contracts omit only the member introduced at their next schema.
            return FrozenEdgeFields.SequenceEqual(Fields[typeof(FloorRouteEdge)]
                       .Where(name => name != nameof(FloorRouteEdge.AuthoredGeometry))) &&
                   FrozenFloorFields.SequenceEqual(Fields[typeof(SavedSpatialFloor)]
                       .Where(name => name != nameof(SavedSpatialFloor.ActivationState))) &&
                   FrozenRoomContentAssignmentFields.SequenceEqual(
                       Fields[typeof(RoomContentAssignment)].Where(name =>
                           name != nameof(RoomContentAssignment.RoomLocalPosition)));
        }

        private static void Write(ContractJsonWriter writer, object value, Type type,
            int schemaVersion = CanonicalSaveSchemaVersions.CurrentWritableTarget)
        {
            writer.Node();
            if (value == null) { writer.Token("null"); return; }
            if (type == typeof(string)) { writer.String((string)value); return; }
            if (type.IsEnum)
            { writer.Token(Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return; }
            if (type == typeof(int) || type == typeof(long))
            { writer.Token(Convert.ToString(value, CultureInfo.InvariantCulture)); return; }
            if (type.IsArray)
            {
                writer.Token("["); int index = 0;
                foreach (object item in (IEnumerable)value)
                {
                    writer.Record();
                    if (index++ != 0) writer.Token(",");
                    Write(writer, item, type.GetElementType(), schemaVersion);
                }
                writer.Token("]"); return;
            }

            writer.Token("{"); string[] names = FieldsFor(type, schemaVersion);
            for (int index = 0; index < names.Length; index++)
            {
                if (index != 0) writer.Token(",");
                writer.String(names[index]); writer.Token(":");
                FieldInfo field = type.GetField(names[index], BindingFlags.Instance | BindingFlags.Public);
                if (field == null) throw new MissingFieldException();
                Write(writer, field.GetValue(value), field.FieldType, schemaVersion);
            }
            writer.Token("}");
        }

        private static bool TryMaterialize(ContractJsonNode node, Type type,
            SpatialIssueCollector issues, int schemaVersion, out object value)
        {
            value = null;
            try
            {
                value = Materialize(node, type, schemaVersion);
                return true;
            }
            catch (OverflowException)
            {
                issues.Add(SpatialContractIssue.IntegerOverflow);
            }
            catch (InvalidCastException)
            {
                issues.Add(SpatialContractIssue.WrongFieldType);
            }
            catch
            {
                issues.Add(SpatialContractIssue.InvalidField);
            }
            return false;
        }

        private static object Materialize(ContractJsonNode node, Type type, int schemaVersion)
        {
            if (node.Kind == ContractJsonKind.Null)
            {
                if (type.IsValueType) throw new InvalidCastException();
                return null;
            }
            if (type == typeof(string)) return node.Text;
            if (type == typeof(int))
                return int.Parse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            if (type == typeof(long))
                return long.Parse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            if (type.IsEnum)
            {
                int numeric = int.Parse(node.Text, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture);
                return Enum.ToObject(type, numeric);
            }
            if (type.IsArray)
            {
                Type elementType = type.GetElementType();
                Array array = Array.CreateInstance(elementType, node.Items.Count);
                for (int index = 0; index < node.Items.Count; index++)
                    array.SetValue(Materialize(node.Items[index], elementType, schemaVersion), index);
                return array;
            }

            object instance = Activator.CreateInstance(type);
            string[] names = FieldsFor(type, schemaVersion);
            for (int index = 0; index < names.Length; index++)
            {
                FieldInfo field = type.GetField(names[index], BindingFlags.Instance | BindingFlags.Public);
                if (field == null) throw new MissingFieldException(type.FullName, names[index]);
                field.SetValue(instance, Materialize(ContractJson.Field(node, index), field.FieldType, schemaVersion));
            }
            return instance;
        }

        private static void NormalizeNativeAuthorityForCanonicalBytes(
            CanonicalSpatialAuthorityMarker marker)
        {
            if (marker == null || marker.CreationKind != CanonicalSpatialCreationKind.NativeCanonical) return;
            marker.MigrationTransactionId = null;
            marker.MigrationDescriptorFingerprint = null;
        }

        private static void ValidateAuthority(CanonicalSpatialAuthorityMarker marker,
            SpatialIssueCollector issues)
        {
            if (marker == null) return;
            if (marker.CreationKind == CanonicalSpatialCreationKind.NativeCanonical)
            {
                if (!string.IsNullOrEmpty(marker.MigrationTransactionId) ||
                    !string.IsNullOrEmpty(marker.MigrationDescriptorFingerprint))
                    issues.Add(SpatialContractIssue.InvalidIdentity);
                return;
            }
            if (marker.CreationKind != CanonicalSpatialCreationKind.Migrated) return;
            if (!SpatialMigrationTransactionIdentity.IsCanonicalTransactionId(marker.MigrationTransactionId))
                issues.Add(SpatialContractIssue.InvalidIdentity);
            if (!SpatialContractSha256.IsCanonical(marker.MigrationDescriptorFingerprint))
                issues.Add(SpatialContractIssue.InvalidHash);
        }

        private static void ValidateNode(ContractJsonNode node, Type type, Type declaringType,
            string fieldName, SpatialIssueCollector issues, int schemaVersion)
        {
            if (issues.IsExhausted) return;
            if (type == typeof(string))
            {
                bool nullableAuthorityField = declaringType == typeof(CanonicalSpatialAuthorityMarker) &&
                    (fieldName == nameof(CanonicalSpatialAuthorityMarker.MigrationTransactionId) ||
                     fieldName == nameof(CanonicalSpatialAuthorityMarker.MigrationDescriptorFingerprint));
                if (node.Kind != ContractJsonKind.String &&
                    !(nullableAuthorityField && node.Kind == ContractJsonKind.Null))
                    issues.Add(SpatialContractIssue.WrongFieldType);
                return;
            }
            if (type == typeof(int) || type == typeof(long) || type.IsEnum)
            {
                if (node.Kind != ContractJsonKind.Number)
                { issues.Add(SpatialContractIssue.WrongFieldType); return; }
                int integer = 0; long longInteger;
                bool parsed = type == typeof(long)
                    ? long.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out longInteger)
                    : int.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out integer);
                if (!parsed) { issues.Add(SpatialContractIssue.IntegerOverflow); return; }
                if (type.IsEnum && !Enum.IsDefined(type, integer)) issues.Add(SpatialContractIssue.UndefinedEnum);
                return;
            }
            if (type.IsArray)
            {
                if (node.Kind != ContractJsonKind.Array)
                { issues.Add(SpatialContractIssue.WrongFieldType); return; }
                foreach (ContractJsonNode item in node.Items)
                { ValidateNode(item, type.GetElementType(), null, null, issues, schemaVersion); if (issues.IsExhausted) break; }
                return;
            }
            if (node.Kind == ContractJsonKind.Null) return;
            string[] names = FieldsFor(type, schemaVersion);
            if (!ContractJson.ValidateShape(node, names, issues)) return;
            for (int index = 0; index < names.Length && !issues.IsExhausted; index++)
                ValidateNode(ContractJson.Field(node, index), type.GetField(names[index]).FieldType,
                    type, names[index], issues, schemaVersion);
        }

        private static SpatialContractResult<T> Result<T>(T value, SpatialIssueCollector issues) =>
            new SpatialContractResult<T>(value, issues.ToArray());
        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int index = 0; index < left.Length; index++) if (left[index] != right[index]) return false;
            return true;
        }
    }
}
