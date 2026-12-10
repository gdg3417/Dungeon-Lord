#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Isolated export. The frozen production manifest and all coarse runtime consumers stay separate.
    public static class FineGeometryAuthoring
    {
        public const string InputPath = "ContentAuthoring/DungeonSpatialFineGeometry/fine_geometry.csv";
        public const string OutputPath = "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json";

        [Serializable]
        private sealed class Export
        {
            public string Schema = "dungeon_spatial_fine_geometry";
            public int Version = 1;
            public string SourceSha256;
            public string Status = "feasibility_fixture";
            public Row[] Rows;
        }

        [Serializable]
        private sealed class Row
        {
            public string Id;
            public string Kind;
            public int[] Values;
        }

        internal static byte[] Build(byte[] input)
        {
            string csv = new UTF8Encoding(false, true).GetString(input).Replace("\r\n", "\n");
            if (!StrictCsv.TryParse(csv, out var rows) || rows.Count < 2 ||
                !rows[0].SequenceEqual(new[] { "Id", "Kind", "A", "B", "C", "D", "E", "F", "G" }))
                throw new InvalidDataException("fine.authoring.invalid_csv");
            var content = rows.Skip(1).Select(Parse).OrderBy(row => row.Kind, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
            if (content.GroupBy(row => (row.Kind, row.Id)).Any(group => group.Count() != 1))
                throw new InvalidDataException("fine.authoring.duplicate_id");
            foreach (var actor in content.Where(row => row.Kind == "Actor"))
            {
                var attacks = content.Where(row => row.Id == actor.Id &&
                    (row.Kind == "Melee" || row.Kind == "Projectile" || row.Kind == "Manifested")).ToArray();
                if (attacks.Length != 1 || attacks[0].Values[1] > actor.Values[3])
                    throw new InvalidDataException("fine.authoring.invalid_attack");
            }
            return ProductionSpatialGeneratedSetParser.SerializeCanonical(new Export
            {
                SourceSha256 = SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(csv)),
                Rows = content
            });
        }

        private static Row Parse(string[] cells)
        {
            if (cells.Length != 9 || cells[0].Length == 0 ||
                cells[0].Any(ch => !(ch >= 'a' && ch <= 'z') && !(ch >= '0' && ch <= '9') && ch != '.' && ch != '_'))
                throw new InvalidDataException("fine.authoring.invalid_id");

            string kind = cells[1];
            int count;
            switch (kind)
            {
                case "Actor": count = 5; break;
                case "Monster":
                case "Trap":
                case "Loot": count = 6; break;
                case "Room":
                case "Melee":
                case "Projectile":
                case "Manifested": count = 3; break;
                case "Timing": count = 7; break;
                default: throw new InvalidDataException("fine.authoring.invalid_kind");
            }
            var values = new int[count];
            for (int i = 0; i < count; i++)
            {
                bool flag = (kind == "Monster" || kind == "Trap" || kind == "Loot") && i >= 3;
                if (!int.TryParse(cells[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                    cells[i + 2] != value.ToString(CultureInfo.InvariantCulture) ||
                    (flag ? value < 0 || value > 1 : value <= 0))
                    throw new InvalidDataException("fine.authoring.invalid_value");
                values[i] = value;
            }
            if (cells.Skip(2 + count).Any(cell => cell.Length != 0) ||
                (kind == "Actor" && values[4] > values[3]))
                throw new InvalidDataException("fine.authoring.invalid_value");
            return new Row { Id = cells[0], Kind = kind, Values = values };
        }

        public static void ExportForFeasibility()
        {
            byte[] candidate = Build(File.ReadAllBytes(InputPath));
            if (File.Exists(OutputPath) && File.ReadAllBytes(OutputPath).SequenceEqual(candidate)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            string temporary = OutputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, candidate);
                if (File.Exists(OutputPath)) File.Replace(temporary, OutputPath, null);
                else File.Move(temporary, OutputPath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            Debug.Log("Fine geometry feasibility export written.");
        }
    }
}
#endif
