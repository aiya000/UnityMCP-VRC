using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace UnityMCP.Editor
{
    // Reads and writes UserSettings/UnityMCP.json. That directory is git-ignored by Unity's default
    // .gitignore, so the file is machine-local. On first load the file is created with defaults and
    // a freshly-generated auth token.
    internal sealed class UnityMCPConfig
    {
        private static UnityMCPConfig _instance;
        public static UnityMCPConfig Instance
        {
            get
            {
                if (_instance == null) _instance = Load();
                return _instance;
            }
        }

        [JsonProperty("bindAddress")]
        public string BindAddress { get; set; } = "127.0.0.1";

        [JsonProperty("bindAllInterfaces")]
        public bool BindAllInterfaces { get; set; } = false;

        [JsonProperty("port")]
        public int Port { get; set; } = 8080;

        [JsonProperty("authToken")]
        public string AuthToken { get; set; }

        private static string ConfigPath =>
            Path.Combine(
                Path.GetDirectoryName(Application.dataPath),
                "UserSettings",
                "UnityMCP.json");

        private static UnityMCPConfig Load()
        {
            var path = ConfigPath;
            bool isNew = !File.Exists(path);
            UnityMCPConfig config = null;

            if (!isNew)
            {
                try
                {
                    config = JsonConvert.DeserializeObject<UnityMCPConfig>(File.ReadAllText(path))
                             ?? new UnityMCPConfig();
                }
                catch (Exception e)
                {
                    Debug.LogError($"[UnityMCP] Failed to read config: {e.Message}");
                    config = new UnityMCPConfig();
                    isNew = true;
                }
            }
            else
            {
                config = new UnityMCPConfig();
            }

            if (config.BindAllInterfaces && config.BindAddress != "127.0.0.1")
                Debug.LogError("[UnityMCP] Config conflict: bindAllInterfaces=true overrides bindAddress.");

            bool dirty = isNew;
            if (string.IsNullOrEmpty(config.AuthToken))
            {
                config.AuthToken = Guid.NewGuid().ToString();
                dirty = true;
            }

            if (dirty) config.Save();
            return config;
        }

        public void Save()
        {
            var path = ConfigPath;
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogError($"[UnityMCP] Failed to save config: {e.Message}");
            }
        }

        public void RegenerateToken()
        {
            AuthToken = Guid.NewGuid().ToString();
            Save();
        }
    }
}
