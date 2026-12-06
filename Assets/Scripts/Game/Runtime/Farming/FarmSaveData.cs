using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PWTA.Game
{
    [Serializable]
    public struct FarmTileSaveRecord
    {
        public int x;
        public int y;
        public string cropName;
        public float growth;
        public float moisture;
    }

    /// <summary>Serializable snapshot of cleared cells, removed grid objects, and active farm plots for one map.</summary>
    [Serializable]
    public sealed class FarmSaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string mapId = "";
        public float tileSize = 1.5f;
        public List<Vector2Int> clearedCells = new List<Vector2Int>();
        public List<string> removedObjectKeys = new List<string>();
        public List<FarmTileSaveRecord> tiles = new List<FarmTileSaveRecord>();
    }

    /// <summary>Persistence backend for <see cref="FarmSaveData"/> (file-based in Play, in-memory in tests).</summary>
    public interface IFarmSaveStore
    {
        bool TryLoad(string mapId, out FarmSaveData data);
        void Save(string mapId, FarmSaveData data);
        void Delete(string mapId);
    }

    /// <summary>Stores one JSON file per map under <c>Application.persistentDataPath/Saves/</c>.</summary>
    public sealed class FileFarmSaveStore : IFarmSaveStore
    {
        private readonly string directory;

        public FileFarmSaveStore(string baseDirectory = null)
        {
            directory = string.IsNullOrEmpty(baseDirectory)
                ? Path.Combine(Application.persistentDataPath, "Saves")
                : baseDirectory;
        }

        public string PathFor(string mapId) => Path.Combine(directory, Sanitize(mapId) + "-farm.json");

        public bool TryLoad(string mapId, out FarmSaveData data)
        {
            string path = PathFor(mapId);
            if (!File.Exists(path))
            {
                data = null;
                return false;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                data = JsonUtility.FromJson<FarmSaveData>(json);
                return data != null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to load farm save '{path}': {ex.Message}");
                data = null;
                return false;
            }
        }

        public void Save(string mapId, FarmSaveData data)
        {
            if (data == null)
                return;
            try
            {
                Directory.CreateDirectory(directory);
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(PathFor(mapId), json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to save farm state for '{mapId}': {ex.Message}");
            }
        }

        public void Delete(string mapId)
        {
            string path = PathFor(mapId);
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to delete farm save '{path}': {ex.Message}");
            }
        }

        private static string Sanitize(string mapId)
        {
            string raw = string.IsNullOrWhiteSpace(mapId) ? "default" : mapId.Trim();
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }
    }

    /// <summary>In-memory save store for Edit Mode unit tests (no disk I/O).</summary>
    public sealed class InMemoryFarmSaveStore : IFarmSaveStore
    {
        private readonly Dictionary<string, string> entries = new Dictionary<string, string>(StringComparer.Ordinal);

        public bool TryLoad(string mapId, out FarmSaveData data)
        {
            if (entries.TryGetValue(mapId ?? "", out string json))
            {
                data = JsonUtility.FromJson<FarmSaveData>(json);
                return data != null;
            }
            data = null;
            return false;
        }

        public void Save(string mapId, FarmSaveData data)
        {
            if (data != null)
                entries[mapId ?? ""] = JsonUtility.ToJson(data);
        }

        public void Delete(string mapId) => entries.Remove(mapId ?? "");
    }
}
