using UnityEngine;
using UnityEditor;
using System;

namespace UnityMCP.Editor
{
    public class UnityMCPWindow : EditorWindow
    {
        private double lastRepaint;

        [MenuItem("UnityMCP/Debug Window", false, 1)]
        public static void ShowWindow()
        {
            GetWindow<UnityMCPWindow>("UnityMCP Debug");
        }

        void OnEnable()
        {
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
        }

        // Repaint a couple of times a second so the live values (uptime, "x ago",
        // connected durations, queue depth) keep ticking while the window is open.
        void Tick()
        {
            if (EditorApplication.timeSinceStartup - lastRepaint >= 0.5)
            {
                lastRepaint = EditorApplication.timeSinceStartup;
                Repaint();
            }
        }

        void OnGUI()
        {
            try
            {
                EditorGUILayout.Space(10);
                GUILayout.Label("UnityMCP Debug", EditorStyles.boldLabel);
                EditorGUILayout.Space(5);

                DrawServerStatus();
                EditorGUILayout.Space(5);
                DrawClients();
                EditorGUILayout.Space(5);
                DrawAddress();
                EditorGUILayout.Space(5);
                DrawSettings();
                EditorGUILayout.Space(5);
                DrawLastRequest();
                EditorGUILayout.Space(5);
                DrawEditorState();

                EditorGUILayout.Space(8);
                DrawLoggingToggle();

                EditorGUILayout.Space(10);
                if (GUILayout.Button("Restart Server", GUILayout.Height(30)))
                {
                    UnityMCPConnection.RetryConnection();
                }

                EditorGUILayout.Space(10);
                if (!string.IsNullOrEmpty(UnityMCPConnection.LastErrorMessage))
                {
                    EditorGUILayout.LabelField("Last Error:", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox(UnityMCPConnection.LastErrorMessage, MessageType.Error);
                }
            }
            catch (Exception e)
            {
                EditorGUILayout.HelpBox($"Error in debug window: {e.Message}", MessageType.Error);
            }
        }

        // The authoritative signal: did the plugin actually bind the port and is it accepting
        // connections? If this is red, another process is likely holding the port (see Last Error).
        private static void DrawServerStatus()
        {
            bool listening = UnityMCPConnection.IsListening;
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Server:", GUILayout.Width(110));
            GUI.color = listening ? Color.green : Color.red;
            string text = listening
                ? $"Listening  ·  up {FormatDuration(DateTime.UtcNow - UnityMCPConnection.ServerStartedUtc)}"
                : "NOT listening (port unavailable?)";
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
            GUI.color = Color.white;
            EditorGUILayout.EndHorizontal();
        }

        // How many MCP clients (Claude sessions) are attached, with each one's remote endpoint and
        // how long it's been connected. With the server healthy, zero clients is normal (idle).
        private static void DrawClients()
        {
            var clients = UnityMCPConnection.GetConnectedClients();
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("MCP Clients:", GUILayout.Width(110));
            GUI.color = clients.Length > 0 ? Color.green : Color.gray;
            EditorGUILayout.LabelField(
                clients.Length > 0 ? $"Connected ({clients.Length})" : "None connected",
                EditorStyles.boldLabel);
            GUI.color = Color.white;
            EditorGUILayout.EndHorizontal();

            foreach (var c in clients)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(24);
                EditorGUILayout.LabelField(
                    $"{c.Endpoint}  ·  {FormatDuration(DateTime.UtcNow - c.ConnectedAtUtc)}",
                    EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }
        }

        private static void DrawAddress()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Address:", GUILayout.Width(110));
            EditorGUILayout.SelectableLabel(
                UnityMCPConnection.ServerUri.ToString(), EditorStyles.textField, GUILayout.Height(20));
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawSettings()
        {
            var cfg = UnityMCPConfig.Instance;

            EditorGUILayout.LabelField("Settings", EditorStyles.boldLabel);

            bool newBindAll = EditorGUILayout.ToggleLeft("Bind all network interfaces", cfg.BindAllInterfaces);
            if (newBindAll != cfg.BindAllInterfaces)
            {
                cfg.BindAllInterfaces = newBindAll;
                cfg.Save();
                UnityMCPConnection.RetryConnection();
            }

            if (!cfg.BindAllInterfaces)
            {
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Bind Address:", GUILayout.Width(110));
                string newAddr = EditorGUILayout.DelayedTextField(cfg.BindAddress);
                if (newAddr != cfg.BindAddress)
                {
                    cfg.BindAddress = newAddr;
                    cfg.Save();
                    UnityMCPConnection.RetryConnection();
                }
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Auth Token:", GUILayout.Width(110));
                EditorGUILayout.SelectableLabel(cfg.AuthToken, EditorStyles.textField, GUILayout.Height(20));
                if (GUILayout.Button("Copy", GUILayout.Width(50)))
                    GUIUtility.systemCopyBuffer = cfg.AuthToken;
                if (GUILayout.Button("Regenerate", GUILayout.Width(90)))
                {
                    cfg.RegenerateToken();
                    UnityMCPConnection.RetryConnection();
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        // Confirms the link is actually doing work, not just idle-connected.
        private static void DrawLastRequest()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Last request:", GUILayout.Width(110));
            string text = UnityMCPConnection.TotalRequestCount == 0
                ? "none yet"
                : $"{UnityMCPConnection.LastRequestType}  ·  {FormatDuration(DateTime.UtcNow - UnityMCPConnection.LastRequestUtc)} ago" +
                  $"  ·  {UnityMCPConnection.TotalRequestCount} total";
            EditorGUILayout.LabelField(text);
            EditorGUILayout.EndHorizontal();
        }

        // Surfaces the conditions that make a tool call stall: Unity compiling, or work backed up
        // in the main-thread queue (e.g. the Editor is unfocused and throttled).
        private static void DrawEditorState()
        {
            bool compiling = EditorApplication.isCompiling;
            int queued = EditorUtilities.PendingMainThreadActions;
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Editor:", GUILayout.Width(110));
            GUI.color = (compiling || queued > 0) ? Color.yellow : Color.white;
            EditorGUILayout.LabelField($"{(compiling ? "Compiling…" : "Ready")}  ·  main-thread queue: {queued}");
            GUI.color = Color.white;
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawLoggingToggle()
        {
            bool current = UnityMCPConnection.IsLoggingEnabled;
            bool updated = EditorGUILayout.ToggleLeft(
                $"Forward Unity logs to clients  (buffered: {UnityMCPConnection.BufferedLogCount})",
                current);
            if (updated != current)
            {
                UnityMCPConnection.IsLoggingEnabled = updated;
            }
        }

        private static string FormatDuration(TimeSpan ts)
        {
            if (ts.TotalSeconds < 0) ts = TimeSpan.Zero;
            if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes:00}m";
            if (ts.TotalMinutes >= 1) return $"{ts.Minutes}m {ts.Seconds:00}s";
            return $"{ts.Seconds}s";
        }
    }
}
