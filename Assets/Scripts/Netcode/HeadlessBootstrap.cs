using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    /// <summary>
    /// F5d — inicialização headless robusta para o build de Dedicated Server.
    ///
    /// O build de Dedicated Server REMOVE o módulo IMGUI, então o OnGUI (e o
    /// auto-start no Start) do OnlineLobbyMenu não rodam de forma confiável.
    /// Aqui o "-server" é tratado em RuntimeInitializeOnLoadMethod(AfterSceneLoad):
    /// roda uma vez depois que a primeira cena carregou, com NetworkManager.singleton
    /// já garantido — sem depender de IMGUI nem da ordem de Start dos componentes.
    /// Só age se o argumento estiver presente, então é inócuo no jogo normal.
    /// </summary>
    public static class HeadlessBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool startServer = HasArg(args, "-server");
#if UNITY_SERVER
            startServer = true;
#if DEBUG
            if (Debug.isDebugBuild && HasArg(args, "-load-test-client")) startServer = false;
#endif
#endif
            if (!startServer)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                Application.deepLinkActivated -= OpenInvite;
                Application.deepLinkActivated += OpenInvite;
                QueueInviteUrl(Application.absoluteURL);
#elif UNITY_STANDALONE_LINUX && !UNITY_EDITOR
                if (!Application.isBatchMode) RegisterLinuxInvites();
#endif
                foreach (var arg in args)
                    QueueInviteUrl(arg);
                if ((OnlineRoomBrowser.PendingInvite != null || HasArg(args, "-online-join")) && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != NetworkLobby.SceneName)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(NetworkLobby.SceneName);
                return;
            }

            AudioListener.volume = 0f;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var nm = NetworkManager.singleton;
            var found = Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            var mgr = nm != null ? nm : (found.Length > 0 ? found[0] : null);

            Debug.Log("[Net] HeadlessBootstrap(-server): scene=" + scene.name
                + " singleton=" + (nm != null)
                + " foundNM=" + found.Length
                + (found.Length > 0 ? " (" + found[0].GetType().Name + ", active=" + found[0].gameObject.activeInHierarchy + ")" : "")
                + " serverActive=" + NetworkServer.active);

            if (mgr == null && scene.name != NetworkLobby.SceneName)
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(NetworkLobby.SceneName);
                return;
            }
            if (mgr != null && mgr.enabled && !NetworkServer.active && !NetworkClient.active)
            {
                mgr.maxConnections += OnlineVersionAuthenticator.SpectatorLimit;
                mgr.StartServer();
            }
        }

        static bool QueueInviteUrl(string url)
        {
            const string prefix = "sb6://join/";
            return url != null && url.StartsWith(prefix, System.StringComparison.Ordinal) &&
                OnlineRoomBrowser.QueueInvite(url.Substring(prefix.Length));
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static void OpenInvite(string url)
        {
            if (NetworkClient.active || NetworkServer.active || !QueueInviteUrl(url)) return;
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != NetworkLobby.SceneName)
                UnityEngine.SceneManagement.SceneManager.LoadScene(NetworkLobby.SceneName);
        }
#endif

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        static void RegisterLinuxInvites()
        {
            try
            {
                var executable = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(executable) || executable.IndexOfAny(new[] { '\n', '\r' }) >= 0) return;
                string data = System.Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                if (string.IsNullOrEmpty(data) || !System.IO.Path.IsPathRooted(data))
                    data = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".local", "share");
                string applications = System.IO.Path.Combine(data, "applications");
                System.IO.Directory.CreateDirectory(applications);
                const string entry = "super-bomberman-6-invite.desktop";
                string path = System.IO.Path.Combine(applications, entry);
                // Desktop Entry unescapes values once before parsing the quoted Exec argument.
                string argument = executable.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$").Replace(((char)96).ToString(), "\\" + (char)96)
                    .Replace("%", "%%").Replace("\\", "\\\\");
                string contents = "[Desktop Entry]\nType=Application\nName=Super Bomberman 6\nNoDisplay=true\n" +
                    "Exec=\"" + argument + "\" %u\nMimeType=x-scheme-handler/sb6;\n";
                if (!System.IO.File.Exists(path) || System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8) != contents)
                    System.IO.File.WriteAllText(path, contents, new System.Text.UTF8Encoding(false));
                try
                {
                    SetLinuxInviteHandler("xdg-mime", "default " + entry + " x-scheme-handler/sb6");
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    SetLinuxInviteHandler("gio", "mime x-scheme-handler/sb6 " + entry);
                }
            }
            catch (System.Exception error) { Debug.LogWarning("Linux room invites: " + error.Message); }
        }

        static void SetLinuxInviteHandler(string utility, string arguments)
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(utility, arguments)
                { UseShellExecute = false });
        }
#endif

        static bool HasArg(string[] a, string x)
        {
            for (int i = 0; i < a.Length; i++)
                if (string.Equals(a[i], x, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
