using Neigerium.PhysicsConverter.Editor;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

public sealed class PhysicsConverterWindow : EditorWindow
{
    [SerializeField] private GameObject source;
    [SerializeField] private GameObject exportSource;
    [SerializeField] private bool bakeModularAvatar = true;
    [SerializeField] private bool addHandCollider = true;
    [SerializeField] private bool addGrabController = true;
    [SerializeField] private bool replaceParticleShader = true;
    private PhysBoneConverter.Result result;
    private string error;
    private Vector2 scroll;
    private bool converting;
    private bool exporting;
    private bool installingVmc;
    private float vmcInstallProgress;
    private string vmcInstallStatus;
    private string vmcInstallError;
    private System.Threading.CancellationTokenSource vmcInstallCancellation;
    private bool installingWarudo;
    private float warudoInstallProgress;
    private string warudoInstallStatus;
    private string warudoInstallError;
    private System.Threading.CancellationTokenSource warudoInstallCancellation;
    private string exportError;
    private string exportMessage;
    [SerializeField] private WindowMode selectedMode;
    [SerializeField] private MainSection selectedSection;
    [SerializeField] private InstallTarget selectedInstallTarget;
    [SerializeField] private string vmcInstallPath = string.Empty;
    [SerializeField] private bool installVmcReplaceAvatar;
    [SerializeField] private bool installVmcSpout;
    private string vmcReplaceAvatarVersion;
    private string vmcSpoutVersion;
    private string vmcReplaceAvatarVersionError;
    private string vmcSpoutVersionError;
    private UnityWebRequest vmcReplaceAvatarReleaseRequest;
    private UnityWebRequest vmcSpoutReleaseRequest;
    [SerializeField] private string warudoInstallPath = string.Empty;

    private enum InstallTarget
    {
        VMC,
        Warudo
    }

    private enum MainSection
    {
        ConvertAndExport,
        ModRuntimeInstall
    }

    private enum WindowMode
    {
        AvatarConvert,
        Export
    }
    private HashSet<string> checkedChildNames = new HashSet<string>(StringComparer.Ordinal);
    [SerializeField] private GameObject childListSource;
    private Vector2 childListScroll;

    private const string _versionURL = "https://raw.githubusercontent.com/Snow1226/PhysicsConverter/refs/heads/main/package.json";
    private static PackageVersion _currentVersion;
    private static PackageVersion _latestVersion;

    private const string _imitatedPhysicsVersionURL = "https://raw.githubusercontent.com/Snow1226/ImitatedPhysics/refs/heads/main/package.json";
    private static PackageVersion _currentImitatedPhysicsVersion;
    private static PackageVersion _latestImitatedPhysicsVersion;
    private static GUIStyle _versionButtonStyle;
    private bool versionRequestStarted;


    [MenuItem("Tools/Neigerium/Physics Converter")]
    private static void Open()
    {
        var window = GetWindow<PhysicsConverterWindow>("Physics Converter");
        window.minSize = new Vector2(365f, 205f);
        if (Selection.activeGameObject && !EditorUtility.IsPersistent(Selection.activeGameObject))
            window.source = Selection.activeGameObject;
    }

    private void OnGUI()
    {
        DrawMainSectionSelector();
        EditorGUILayout.Space(5f);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (selectedSection == MainSection.ConvertAndExport)
            DrawConvertAndExport();
        else
            DrawModRuntimeInstall();
        EditorGUILayout.EndScrollView();
    }

    private void DrawMainSectionSelector()
    {
        using (new GUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            DrawMainSectionButton("Convert＆Export", MainSection.ConvertAndExport);
            DrawMainSectionButton("Mod/Runtime Install", MainSection.ModRuntimeInstall);
        }
    }

    private void DrawMainSectionButton(string label, MainSection section)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(EditorGUIUtility.singleLineHeight + 8f), GUILayout.ExpandWidth(true));
        bool selected = selectedSection == section;
        if (Event.current.type == EventType.Repaint)
        {
            var background = selected
                ? new Color(0.24f, 0.52f, 0.94f)
                : EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.78f, 0.78f, 0.78f);
            EditorGUI.DrawRect(rect, background);
        }
        var style = new GUIStyle(EditorStyles.boldLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(8, 8, 4, 4)
        };
        style.normal.textColor = selected ? Color.white : EditorStyles.label.normal.textColor;
        if (GUI.Button(rect, label, style) && selectedSection != section)
        {
            selectedSection = section;
            scroll = Vector2.zero;
            GUI.FocusControl(null);
            Repaint();
        }
    }

    private void DrawModRuntimeInstall()
    {
        EditorGUILayout.LabelField("Mod/Runtime Install", new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 20
        }, GUILayout.Height(28f));
        EditorGUILayout.Space(5f);
        using (new GUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            DrawInstallTargetButton("for VMC", InstallTarget.VMC);
            DrawInstallTargetButton("for Warudo", InstallTarget.Warudo);
        }
        EditorGUILayout.Space(10f);
        if (selectedInstallTarget == InstallTarget.VMC)
        {
            vmcInstallPath = DrawInstallPath("VMC Install Path", vmcInstallPath);

        }
        else
        {
            warudoInstallPath = DrawInstallPath("Warudo Install Path", warudoInstallPath);
            using (new EditorGUI.DisabledScope(installingWarudo))
            {
                if (GUILayout.Button("自動検出 / Auto Detect", GUILayout.Height(24f)))
                {
                    if (SteamWarudoLocator.TryFind(out string detected, out string detectionError))
                    {
                        warudoInstallPath = detected;
                        warudoInstallError = null;
                        warudoInstallStatus = "Steam版Warudoを検出しました。\n" + detected;
                        GUI.FocusControl(null);
                    }
                    else
                    {
                        warudoInstallStatus = null;
                        warudoInstallError = detectionError;
                    }
                }
            }
        }
        EditorGUILayout.Space(5f);
        EditorGUILayout.HelpBox("GitHubから該当ファイルをダウンロードし、インストールします。\nDownloads the required files from GitHub and installs them.", MessageType.Info);
        if (selectedInstallTarget == InstallTarget.VMC)
        {
            EditorGUILayout.Space(10f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.HelpBox("VirtualMotionCapture v.0.61r1以降が必要です。\nVirtualMotionCapture v.0.61r1 or later is required.", MessageType.Info);
                installVmcReplaceAvatar = EditorGUILayout.ToggleLeft(new GUIContent(ReleaseCaption("VMC ReplaceAvatar", vmcReplaceAvatarVersion, vmcReplaceAvatarVersionError), vmcReplaceAvatarVersionError), installVmcReplaceAvatar);
                installVmcSpout = EditorGUILayout.ToggleLeft(new GUIContent(ReleaseCaption("VMC Spout", vmcSpoutVersion, vmcSpoutVersionError), vmcSpoutVersionError), installVmcSpout);
            }
            EditorGUILayout.Space(10f);
            using (new EditorGUI.DisabledScope(installingVmc || EditorApplication.isPlayingOrWillChangePlaymode ||
                (!installVmcReplaceAvatar && !installVmcSpout) || string.IsNullOrWhiteSpace(vmcInstallPath)))
            {
                if (GUILayout.Button("Install", GUILayout.Height(26f)))
                    InstallVmcMods();
            }
            if (installingVmc)
            {
                var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
                EditorGUI.ProgressBar(rect, vmcInstallProgress, vmcInstallStatus ?? "Installing...");
            }
            else if (!string.IsNullOrEmpty(vmcInstallStatus))
                EditorGUILayout.HelpBox(vmcInstallStatus, MessageType.Info);
            if (!string.IsNullOrEmpty(vmcInstallError))
                EditorGUILayout.HelpBox(vmcInstallError, MessageType.Error);
        }
        else
        {
            EditorGUILayout.Space(10f);
            using (new EditorGUI.DisabledScope(installingWarudo || EditorApplication.isPlayingOrWillChangePlaymode ||
                string.IsNullOrWhiteSpace(warudoInstallPath)))
            {
                if (GUILayout.Button("Install", GUILayout.Height(26f)))
                    InstallWarudoRuntime();
            }
            if (installingWarudo)
            {
                var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
                EditorGUI.ProgressBar(rect, warudoInstallProgress, warudoInstallStatus ?? "Installing...");
            }
            else if (!string.IsNullOrEmpty(warudoInstallStatus))
                EditorGUILayout.HelpBox(warudoInstallStatus, MessageType.Info);
            if (!string.IsNullOrEmpty(warudoInstallError))
                EditorGUILayout.HelpBox(warudoInstallError, MessageType.Error);
        }
    }

    private async void InstallVmcMods()
    {
        if (installingVmc) return;
        installingVmc = true;
        vmcInstallError = null;
        vmcInstallStatus = null;
        vmcInstallProgress = 0f;
        var cancellation = new System.Threading.CancellationTokenSource();
        vmcInstallCancellation = cancellation;
        try
        {
            if (string.IsNullOrWhiteSpace(vmcInstallPath) || !Directory.Exists(Path.Combine(vmcInstallPath, "Plugins")))
            {
                vmcInstallError = "VirtualMotionCapture v.0.61r1以降が必要です。\nVMC Install Path直下にPluginsフォルダーがありません。\n\nVirtualMotionCapture v.0.61r1 or later is required.\nThe Plugins folder was not found directly inside VMC Install Path.";
                EditorUtility.DisplayDialog("VMC Version Required", vmcInstallError, "OK");
                return;
            }
            string message = await VmcModInstaller.InstallAsync(vmcInstallPath, installVmcReplaceAvatar, installVmcSpout,
                (status, progress) =>
                {
                    if (!this) return;
                    vmcInstallStatus = status;
                    vmcInstallProgress = progress;
                    Repaint();
                }, cancellation.Token);
            if (this)
            {
                vmcInstallStatus = "インストール完了 / Installation complete\n" + message;
                StartReleaseVersionRequests();
            }
        }
        catch (OperationCanceledException)
        {
            if (this) vmcInstallStatus = "インストールを中止しました。";
        }
        catch (Exception exception)
        {
            if (this)
            {
                vmcInstallStatus = null;
                vmcInstallError = exception.Message;
            }
            Debug.LogException(exception);
        }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(vmcInstallCancellation, cancellation)) vmcInstallCancellation = null;
            installingVmc = false;
            if (this) Repaint();
        }
    }

    private async void InstallWarudoRuntime()
    {
        if (installingWarudo) return;
        installingWarudo = true;
        warudoInstallError = null;
        warudoInstallStatus = null;
        warudoInstallProgress = 0f;
        var cancellation = new System.Threading.CancellationTokenSource();
        warudoInstallCancellation = cancellation;
        try
        {
            string message = await VmcModInstaller.InstallWarudoAsync(warudoInstallPath,
                (status, progress) =>
                {
                    if (!this) return;
                    warudoInstallStatus = status;
                    warudoInstallProgress = progress;
                    Repaint();
                }, cancellation.Token);
            if (this)
                warudoInstallStatus = "インストール完了 / Installation complete\n" + message;
        }
        catch (OperationCanceledException)
        {
            if (this) warudoInstallStatus = "インストールを中止しました。";
        }
        catch (Exception exception)
        {
            if (this)
            {
                warudoInstallStatus = null;
                warudoInstallError = exception.Message;
            }
            Debug.LogException(exception);
        }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(warudoInstallCancellation, cancellation)) warudoInstallCancellation = null;
            installingWarudo = false;
            if (this) Repaint();
        }
    }

    private static string DrawInstallPath(string label, string path)
    {
        EditorGUILayout.LabelField(label);
        using (new GUILayout.HorizontalScope())
        {
            path = EditorGUILayout.TextField(path);
            if (GUILayout.Button("参照…", GUILayout.Width(64f)))
            {
                string selected = EditorUtility.OpenFolderPanel(label + "を選択", Directory.Exists(path) ? path : string.Empty, string.Empty);
                if (!string.IsNullOrEmpty(selected))
                {
                    path = selected;
                    GUI.FocusControl(null);
                }
            }
        }
        return path;
    }

    private void DrawInstallTargetButton(string label, InstallTarget target)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(EditorGUIUtility.singleLineHeight + 8f), GUILayout.ExpandWidth(true));
        bool selected = selectedInstallTarget == target;
        if (Event.current.type == EventType.Repaint)
        {
            var background = selected
                ? new Color(0.24f, 0.52f, 0.94f)
                : EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.78f, 0.78f, 0.78f);
            EditorGUI.DrawRect(rect, background);
        }
        var style = new GUIStyle(EditorStyles.boldLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(8, 8, 4, 4)
        };
        style.normal.textColor = selected ? Color.white : EditorStyles.label.normal.textColor;
        if (GUI.Button(rect, label, style))
        {
            selectedInstallTarget = target;
            GUI.FocusControl(null);
            Repaint();
        }
    }

    private void DrawConvertAndExport()
    {

        float versionBoxWidth = 0f;
        int versionBoxCount = 0;
        if (_currentVersion != null)
        {
            versionBoxWidth = GetVersionButtonStyle().CalcSize(new GUIContent("PhysicsConverter\n" +
                GetVersionText(_currentVersion, _latestVersion ?? _currentVersion))).x;
            versionBoxCount++;
        }
        if (_currentImitatedPhysicsVersion != null)
        {
            versionBoxWidth = Mathf.Max(versionBoxWidth, GetVersionButtonStyle().CalcSize(new GUIContent("ImitatedPhysics\n" +
                GetVersionText(_currentImitatedPhysicsVersion, _latestImitatedPhysicsVersion ?? _currentImitatedPhysicsVersion))).x);
            versionBoxCount++;
        }
        bool stackVersionBoxes = versionBoxWidth * versionBoxCount + 225f > position.width;
        using (new GUILayout.HorizontalScope())
        {
            var titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 20,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(4, 10, 0, 0)
            };
            GUILayout.Label("Physics Converter", titleStyle,
                GUILayout.Width(195f), GUILayout.Height(stackVersionBoxes ? Mathf.Max(64f, versionBoxCount * 52f) : 64f));
            GUILayout.FlexibleSpace();
            if (stackVersionBoxes)
                GUILayout.BeginVertical(GUILayout.Width(versionBoxWidth));
            else
                GUILayout.BeginHorizontal(GUILayout.ExpandWidth(false));
            if (_currentVersion != null)
                DrawVersionButton("PhysicsConverter", _currentVersion, _latestVersion ?? _currentVersion, versionBoxWidth);
            if (_currentImitatedPhysicsVersion != null)
                DrawVersionButton("ImitatedPhysics", _currentImitatedPhysicsVersion,
                    _latestImitatedPhysicsVersion ?? _currentImitatedPhysicsVersion, versionBoxWidth);
            if (stackVersionBoxes)
                GUILayout.EndVertical();
            else
                GUILayout.EndHorizontal();
        }
        if (!versionRequestStarted)
        {
            versionRequestStarted = true;
            CoroutineHandler.StartStaticCoroutine(GetLatestVersion());
        }
        EditorGUILayout.Space(5f);

        DrawModeSelector();
        EditorGUILayout.Space(10f);

        if (selectedMode == WindowMode.AvatarConvert)
        {
            EditorGUI.BeginChangeCheck();
            source = (GameObject)EditorGUILayout.ObjectField("Target Avatar", source, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck())
            {
                result = null;
                error = null;
            }

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Convert Option", EditorStyles.boldLabel);
            bakeModularAvatar = EditorGUILayout.ToggleLeft("Modular Avatar BakeAvatar", bakeModularAvatar);
            addHandCollider = EditorGUILayout.ToggleLeft("Add HandCollider", addHandCollider);
            addGrabController = EditorGUILayout.ToggleLeft("Add GrabController", addGrabController);
            replaceParticleShader = EditorGUILayout.ToggleLeft("ReplaceParticleShader", replaceParticleShader);
            EditorGUILayout.Space(10f);

            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (playing)
                EditorGUILayout.HelpBox("Edit Mode で実行してください。", MessageType.Warning);

            using (new EditorGUI.DisabledScope(!source || EditorUtility.IsPersistent(source) || playing || converting))
            {
                if (GUILayout.Button("Convert", GUILayout.Height(26f)))
                    QueueConversion();
            }

            EditorGUILayout.Space(10f);
            DrawChildObjectList();

            if (!string.IsNullOrEmpty(error))
                EditorGUILayout.HelpBox(error, MessageType.Error);

            if (result != null && result.Root)
            {
                EditorGUILayout.HelpBox(
                    $"{result.Root.name} に PhysBone {result.BoneCount} 件、コライダー {result.ColliderCount} 件、Constraint {result.ConstraintCount} 件を移行しました。",
                    MessageType.Info);
                foreach (string warning in result.Warnings)
                    EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }
        }

        if (selectedMode == WindowMode.Export)
        {
            exportSource = (GameObject)EditorGUILayout.ObjectField("Target Avatar", exportSource, typeof(GameObject), true);
            EditorGUILayout.Space(10f);
            using (new EditorGUI.DisabledScope(!exportSource || EditorApplication.isPlayingOrWillChangePlaymode || exporting || converting))
            {
                if (GUILayout.Button("Export for VMC Mod", GUILayout.Height(26f)))
                    SaveAvatar(exportSource);
            }
        }

        if (selectedMode == WindowMode.Export)
        {
            if (!string.IsNullOrEmpty(exportError))
                EditorGUILayout.HelpBox(exportError, MessageType.Error);
            if (!string.IsNullOrEmpty(exportMessage))
                EditorGUILayout.HelpBox(exportMessage, MessageType.Info);
        }

    }

    private void SaveAvatar(GameObject avatar)
    {
        string path = EditorUtility.SaveFilePanel("VMCMod Avatar Save", "", avatar.name, "avatar");
        if (string.IsNullOrEmpty(path))
            return;
        exportError = null;
        exportMessage = null;
        exporting = true;
        EditorApplication.delayCall += () =>
        {
            try
            {
                VmcAvatarExporter.Save(avatar, path);
                if (this)
                    exportMessage = "Avatar を保存しました。\n" + path;
            }
            catch (Exception exception)
            {
                if (this)
                    exportError = exception.Message;
                Debug.LogException(exception);
            }
            finally
            {
                if (this)
                {
                    exporting = false;
                    Repaint();
                }
            }
        };
    }

    private void DrawModeSelector()
    {
        using (new GUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            DrawModeButton("AvatarConvert", WindowMode.AvatarConvert);
            DrawModeButton("Export", WindowMode.Export);
        }
    }

    private void DrawModeButton(string label, WindowMode mode)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(EditorGUIUtility.singleLineHeight + 8f), GUILayout.ExpandWidth(true));
        bool selected = selectedMode == mode;
        if (Event.current.type == EventType.Repaint)
        {
            var background = selected
                ? new Color(0.24f, 0.52f, 0.94f)
                : EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.78f, 0.78f, 0.78f);
            EditorGUI.DrawRect(rect, background);
        }
        var style = new GUIStyle(EditorStyles.boldLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(8, 8, 4, 4)
        };
        style.normal.textColor = selected ? Color.white : EditorStyles.label.normal.textColor;
        if (GUI.Button(rect, label, style))
        {
            selectedMode = mode;
            GUI.FocusControl(null);
            Repaint();
        }
    }

    [Serializable]
    private sealed class ChildSelectionSettings
    {
        public List<string> objectNames = new List<string>();
        public ConvertOptions convertOptions;
    }

    [Serializable]
    private sealed class ConvertOptions
    {
        public bool bakeModularAvatar = true;
        public bool addHandCollider = true;
        public bool addGrabController = true;
        public bool replaceParticleShader = true;
    }

    private void LoadConvertOptions()
    {
        try
        {
            var options = new ConvertOptions();
            if (File.Exists(ChildSelectionPath))
            {
                var settings = new ChildSelectionSettings { convertOptions = options };
                JsonUtility.FromJsonOverwrite(File.ReadAllText(ChildSelectionPath), settings);
                if (settings.convertOptions != null)
                    options = settings.convertOptions;
            }
            bakeModularAvatar = options.bakeModularAvatar;
            addHandCollider = options.addHandCollider;
            addGrabController = options.addGrabController;
            replaceParticleShader = options.replaceParticleShader;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Physics Converter: Convert Option を読み込めませんでした。{exception.Message}");
        }
    }

    private static string ChildSelectionPath => Path.GetFullPath(
        Path.Combine(Application.dataPath, "../UserSettings/PhysicsConverterChildSelection.json"));

    private void OnEnable()
    {
        titleContent = new GUIContent("Physics Converter");
        LoadCheckedChildNames();
        LoadConvertOptions();
        GetCurrentVersion();
        versionRequestStarted = false;
        StartReleaseVersionRequests();
    }

    [Serializable]
    private sealed class GitHubRelease
    {
        public string tag_name;
    }

    private static string ReleaseCaption(string name, string version, string error)
    {
        if (!string.IsNullOrEmpty(version))
            return name + " " + version;
        return name + (string.IsNullOrEmpty(error) ? " (取得中…)" : " (取得失敗)");
    }

    private void StartReleaseVersionRequests()
    {
        StopReleaseVersionRequests();
        vmcReplaceAvatarVersionError = null;
        vmcSpoutVersionError = null;
        vmcReplaceAvatarReleaseRequest = CreateReleaseRequest("VMCReplaceAvatar");
        vmcSpoutReleaseRequest = CreateReleaseRequest("VMCSpout");
        EditorApplication.update += UpdateReleaseVersions;
    }

    private static UnityWebRequest CreateReleaseRequest(string repository)
    {
        var request = UnityWebRequest.Get("https://api.github.com/repos/Snow1226/" + repository + "/releases/latest");
        request.SetRequestHeader("Accept", "application/vnd.github+json");
        request.SetRequestHeader("User-Agent", "PhysicsConverter-UnityEditor");
        request.timeout = 15;
        request.SendWebRequest();
        return request;
    }

    private void UpdateReleaseVersions()
    {
        bool changed = CompleteReleaseRequest(ref vmcReplaceAvatarReleaseRequest,
            ref vmcReplaceAvatarVersion, ref vmcReplaceAvatarVersionError);
        changed |= CompleteReleaseRequest(ref vmcSpoutReleaseRequest,
            ref vmcSpoutVersion, ref vmcSpoutVersionError);
        if (vmcReplaceAvatarReleaseRequest == null && vmcSpoutReleaseRequest == null)
            EditorApplication.update -= UpdateReleaseVersions;
        if (changed)
            Repaint();
    }

    private static bool CompleteReleaseRequest(ref UnityWebRequest request, ref string version, ref string error)
    {
        if (request == null || !request.isDone)
            return false;
        try
        {
            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidOperationException("GitHub release: " + request.error);
            var release = JsonUtility.FromJson<GitHubRelease>(request.downloadHandler.text);
            var match = System.Text.RegularExpressions.Regex.Match(release?.tag_name ?? string.Empty, @"\d+\.\d+\.\d+");
            if (!match.Success)
                throw new FormatException("GitHubのリリースタグからバージョンを取得できませんでした。");
            version = "v" + match.Value;
            error = null;
        }
        catch (Exception exception)
        {
            error = exception.Message;
        }
        finally
        {
            request.Dispose();
            request = null;
        }
        return true;
    }

    private void OnDisable()
    {
        vmcInstallCancellation?.Cancel();
        warudoInstallCancellation?.Cancel();
        StopReleaseVersionRequests();
    }

    private void StopReleaseVersionRequests()
    {
        EditorApplication.update -= UpdateReleaseVersions;
        if (vmcReplaceAvatarReleaseRequest != null)
        {
            vmcReplaceAvatarReleaseRequest.Dispose();
            vmcReplaceAvatarReleaseRequest = null;
        }
        if (vmcSpoutReleaseRequest != null)
        {
            vmcSpoutReleaseRequest.Dispose();
            vmcSpoutReleaseRequest = null;
        }
    }

    private void LoadCheckedChildNames()
    {
        checkedChildNames.Clear();
        try
        {
            if (!File.Exists(ChildSelectionPath))
                return;
            var settings = JsonUtility.FromJson<ChildSelectionSettings>(File.ReadAllText(ChildSelectionPath));
            if (settings?.objectNames != null)
                foreach (var objectName in settings.objectNames)
                    if (objectName != null)
                        checkedChildNames.Add(objectName);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Physics Converter: チェック状態を読み込めませんでした。{exception.Message}");
        }
    }

    private void SaveCheckedChildNames()
    {
        try
        {
            var savedNames = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(ChildSelectionPath))
            {
                var previous = JsonUtility.FromJson<ChildSelectionSettings>(File.ReadAllText(ChildSelectionPath));
                if (previous?.objectNames != null)
                    foreach (var objectName in previous.objectNames)
                        if (objectName != null)
                            savedNames.Add(objectName);
            }
            if (source)
            {
                for (int i = 0; i < source.transform.childCount; i++)
                {
                    string objectName = source.transform.GetChild(i).name;
                    if (checkedChildNames.Contains(objectName))
                        savedNames.Add(objectName);
                    else
                        savedNames.Remove(objectName);
                }
            }
            var settings = new ChildSelectionSettings
            {
                objectNames = new List<string>(savedNames),
                convertOptions = new ConvertOptions
                {
                    bakeModularAvatar = bakeModularAvatar,
                    addHandCollider = addHandCollider,
                    addGrabController = addGrabController,
                    replaceParticleShader = replaceParticleShader
                }
            };
            settings.objectNames.Sort(StringComparer.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(ChildSelectionPath));
            File.WriteAllText(ChildSelectionPath, JsonUtility.ToJson(settings, true));
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Physics Converter: チェック状態を保存できませんでした。{exception.Message}");
        }
    }

    private void DrawChildObjectList()
    {
        if (childListSource != source)
        {
            childListScroll = Vector2.zero;
            childListSource = source;
        }
        if (!source)
            return;

        int childCount = source.transform.childCount;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("変換時に削除するオブジェクト", EditorStyles.boldLabel);
            if (childCount == 0)
            {
                EditorGUILayout.LabelField("子オブジェクトはありません。", EditorStyles.miniLabel);
            }
            else
            {
                float rowHeight = EditorGUIUtility.singleLineHeight + 10f;
                float height = Mathf.Min(240f, childCount * (rowHeight + EditorGUIUtility.standardVerticalSpacing));
                childListScroll = EditorGUILayout.BeginScrollView(childListScroll, GUILayout.Height(height));
                for (int i = 0; i < childCount; i++)
                {
                    var child = source.transform.GetChild(i).gameObject;
                    bool selected = checkedChildNames.Contains(child.name);
                    var rowRect = EditorGUILayout.GetControlRect(false, rowHeight);
                    var backgroundRect = new Rect(rowRect.x, rowRect.y, rowRect.width,
                        rowRect.height + EditorGUIUtility.standardVerticalSpacing);
                    if (Event.current.type == EventType.Repaint)
                    {
                        float shade = EditorGUIUtility.isProSkin
                            ? (i % 2 == 0 ? 0.20f : 0.25f)
                            : (i % 2 == 0 ? 0.82f : 0.90f);
                        EditorGUI.DrawRect(backgroundRect, new Color(shade, shade, shade));
                    }
                    var toggleRect = new Rect(rowRect.x, rowRect.y + 5f, rowRect.width, EditorGUIUtility.singleLineHeight);
                    bool next = EditorGUI.ToggleLeft(toggleRect, new GUIContent(child.name), selected);
                    if (next != selected)
                    {
                        if (next)
                            checkedChildNames.Add(child.name);
                        else
                            checkedChildNames.Remove(child.name);
                    }
                }
                EditorGUILayout.EndScrollView();
            }
        }
        EditorGUILayout.Space(10f);
    }

    private static string GetVersionText(PackageVersion currentVersion, PackageVersion latestVersion)
    {
        string current = "v" + currentVersion.version.TrimStart('v', 'V');
        return currentVersion.Version < latestVersion.Version
            ? current + " -> v" + latestVersion.version.TrimStart('v', 'V')
            : current;
    }

    private static void DrawVersionButton(string packageName, PackageVersion currentVersion,
        PackageVersion latestVersion, float width)
    {
        var style = GetVersionButtonStyle();
        style.normal.textColor = currentVersion.Version < latestVersion.Version
            ? new Color(0.95f, 0.25f, 0.25f)
            : new Color(0.24f, 0.52f, 0.94f);
        GUILayout.Box(packageName + "\n" + GetVersionText(currentVersion, latestVersion),
            style, GUILayout.Width(width), GUILayout.Height(48f));
    }

    private static GUIStyle GetVersionButtonStyle()
    {
        if (_versionButtonStyle != null)
            return _versionButtonStyle;

        _versionButtonStyle = new GUIStyle(EditorStyles.helpBox)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(10, 10, 6, 6)
        };

        return _versionButtonStyle;
    }

    private void QueueConversion()
    {
        SaveCheckedChildNames();
        LoadCheckedChildNames();
        var target = source;
        bool bakeAvatar = bakeModularAvatar;
        bool handColliders = addHandCollider;
        bool grabControllers = addGrabController;
        bool replaceShader = replaceParticleShader;
        var namesToDelete = new HashSet<string>(checkedChildNames, StringComparer.Ordinal);
        converting = true;
        EditorApplication.delayCall += () =>
        {
            if (!this)
                return;
            try
            {
                ConvertSelected(target, bakeAvatar, namesToDelete, handColliders, grabControllers, replaceShader);
            }
            finally
            {
                converting = false;
                Repaint();
            }
        };
    }

    private void ConvertSelected(GameObject target, bool bakeAvatar, HashSet<string> namesToDelete, bool handColliders, bool grabControllers, bool replaceShader)
    {
        result = null;
        error = null;
        try
        {
            result = PhysBoneConverter.ConvertCopy(target, bakeAvatar
                ? (Func<GameObject, GameObject>)(copy =>
                {
                    for (int i = copy.transform.childCount - 1; i >= 0; i--)
                    {
                        var child = copy.transform.GetChild(i).gameObject;
                        if (namesToDelete.Contains(child.name))
                            Undo.DestroyObjectImmediate(child);
                    }
                    return nadena.dev.ndmf.AvatarProcessor.ManualProcessAvatar(copy);
                })
                : null, copy =>
                {
                    if (handColliders)
                        AvatarHandColliderConverter.Add(copy);
                    if (grabControllers)
                        AddGrabControllers(copy);
                    if (bakeAvatar)
                        RemoveBakedComponents(copy);
                    if (replaceShader)
                        ReplaceParticleShaders(copy, bakeAvatar ? copy.name + "(Clone)" : copy.name);
                });
            exportSource = result.Root;
            Selection.activeGameObject = result.Root;
            EditorGUIUtility.PingObject(result.Root);
        }
        catch (Exception exception)
        {
            error = exception.Message;
        }
    }

    private static string CreateMaterialsFolder(string avatarName)
    {
        // Match NDMF AssetSaver.FilterAssetName for the name passed to BuildContext.
        foreach (char invalid in Path.GetInvalidFileNameChars())
            avatarName = avatarName.Replace(invalid, '_');
        if (System.Text.RegularExpressions.Regex.IsMatch(avatarName, @"(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            avatarName = "_" + avatarName;

        string folder = "Assets";
        foreach (var part in new[] { "ZZZ_GeneratedAssets", avatarName.Trim(), "Materials" })
        {
            string path = folder + "/" + part;
            if (!AssetDatabase.IsValidFolder(path) &&
                string.IsNullOrEmpty(AssetDatabase.CreateFolder(folder, part)))
                throw new IOException($"フォルダを作成できませんでした: {path}");
            folder = path;
        }
        return folder;
    }

    private static void ReplaceParticleShaders(GameObject root, string avatarName)
    {
        string folder = null;
        var replacements = new Dictionary<Material, Material>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var original = materials[i];
                if (!original || !original.shader)
                    continue;
                string shaderName;
                switch (original.shader.name)
                {
                    case "Legacy Shaders/Particles/Additive":
                    case "Legacy/Particles/Additrive":
                        shaderName = "Legacy/Particles/AdditriveAlternative";
                        break;
                    case "Legacy Shaders/Particles/~Additive-Multiply":
                        shaderName = "Legacy/Particles/AdditiveMultiplyAlternative";
                        break;
                    case "Legacy Shaders/Particles/Additive (Soft)":
                        shaderName = "Legacy/Particles/AdditiveSoftAlternative";
                        break;
                    case "Legacy Shaders/Particles/Alpha Blended":
                        shaderName = "Legacy/Particles/AlphaBlendedAlternative";
                        break;
                    case "Legacy Shaders/Particles/Anim Alpha Blended":
                        shaderName = "Legacy/Particles/AnimAlphaBlendedAlternative";
                        break;
                    case "Legacy Shaders/Particles/Blend":
                        shaderName = "Legacy/Particles/BlendAlternative";
                        break;
                    case "Legacy Shaders/Particles/Multiply (Double)":
                        shaderName = "Legacy/Particles/MultiplyDoubleAlternative";
                        break;
                    case "Legacy Shaders/Particles/Alpha Blended Premultiply":
                        shaderName = "Legacy/Particles/AlphaBlendedPremultiplyAlternative";
                        break;
                    case "Legacy Shaders/Particles/VertexLit Blended":
                        shaderName = "Legacy/Particles/VertexLitBlendedAlternative";
                        break;
                    case "Particles/Standard Unlit":
                        shaderName = "Particles/Standard UnlitAlternative";
                        break;
                    default:
                        continue;
                }

                if (!replacements.TryGetValue(original, out var replacement))
                {
                    var alternative = Shader.Find(shaderName);
                    if (!alternative)
                        throw new InvalidOperationException($"Shader not found: {shaderName}");

                    // Both shaders use the same properties. Preserve shared references within the copy.
                    replacement = new Material(original) { shader = alternative, name = original.name };
                    replacement.CopyPropertiesFromMaterial(original);
                    folder ??= CreateMaterialsFolder(avatarName);
                    string fileName = original.name;
                    foreach (char invalid in Path.GetInvalidFileNameChars())
                        fileName = fileName.Replace(invalid, '_');
                    if (string.IsNullOrWhiteSpace(fileName) || fileName.StartsWith(".") || fileName.Length > 100)
                        fileName = $"Material_{replacements.Count}";
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.mat");
                    AssetDatabase.CreateAsset(replacement, path);
                    if (!AssetDatabase.Contains(replacement))
                    {
                        DestroyImmediate(replacement);
                        throw new IOException($"マテリアルを保存できませんでした: {path}");
                    }
                    replacements.Add(original, replacement);
                }
                materials[i] = replacement;
                changed = true;
            }
            if (!changed)
                continue;
            Undo.RecordObject(renderer, "Replace Particle Shader");
            renderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
    }

    private static void AddGrabControllers(GameObject root)
    {
        var animator = root.GetComponent<Animator>();
        if (!animator || !animator.isHuman)
        {
            Debug.LogWarning("Physics Converter: Humanoid Animator が見つからないため、ImitatedGrab を追加できません。", root);
            return;
        }
        SetGrabController(animator.GetBoneTransform(HumanBodyBones.LeftHand), animator, false);
        SetGrabController(animator.GetBoneTransform(HumanBodyBones.RightHand), animator, true);
    }

    private static void SetGrabController(Transform hand, Animator animator, bool rightHand)
    {
        if (!hand)
            return;

        var knuckles = rightHand
            ? new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal,
                HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal }
            : new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal,
                HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal };
        var points = new List<Vector3> { hand.position };
        Vector3 knuckleCenter = Vector3.zero;
        int count = 0;
        foreach (var bone in knuckles)
        {
            var finger = animator.GetBoneTransform(bone);
            if (!finger)
                continue;
            points.Add(finger.position);
            knuckleCenter += finger.position;
            count++;
        }
        Vector3 center;
        float radius;
        if (count > 0)
        {
            center = Vector3.Lerp(hand.position, knuckleCenter / count, 0.5f);
            radius = 0f;
            foreach (var point in points)
                radius = Mathf.Max(radius, Vector3.Distance(center, point));
        }
        else
        {
            var lowerArm = animator.GetBoneTransform(rightHand ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            float palmLength = lowerArm ? Vector3.Distance(lowerArm.position, hand.position) * 0.3f : 0f;
            if (palmLength <= 0.0001f)
                palmLength = 0.08f * Mathf.Max(Mathf.Abs(animator.transform.lossyScale.x),
                    Mathf.Abs(animator.transform.lossyScale.y), Mathf.Abs(animator.transform.lossyScale.z));
            Vector3 direction = lowerArm ? (hand.position - lowerArm.position).normalized : hand.forward;
            center = hand.position + direction * palmLength * 0.5f;
            radius = palmLength * 0.5f;
        }

        ImitatedGrab grab = null;
        for (int i = 0; i < hand.childCount; i++)
        {
            var child = hand.GetChild(i);
            if (child.name == "ImitatedGrab" && child.TryGetComponent<ImitatedGrab>(out grab))
                break;
        }
        if (!grab)
        {
            var grabObject = new GameObject(GameObjectUtility.GetUniqueNameForSibling(hand, "ImitatedGrab"));
            Undo.RegisterCreatedObjectUndo(grabObject, "Create Avatar Grab Controller");
            Undo.SetTransformParent(grabObject.transform, hand, "Parent Avatar Grab Controller");
            grab = Undo.AddComponent<ImitatedGrab>(grabObject);
        }
        Undo.RecordObject(grab.transform, "Position Avatar Grab Controller");
        grab.transform.localPosition = hand.InverseTransformPoint(center);
        grab.transform.localRotation = Quaternion.identity;
        grab.transform.localScale = Vector3.one;
        Undo.RecordObject(grab, "Configure Avatar Grab Controller");
        grab.animator = animator;
        grab.checkRightHand = rightHand;
        grab.checkLeftHand = !rightHand;
        // ImitatedGrab.grabRadius is measured in world units.
        grab.grabRadius = radius;

        var oldGrab = hand.GetComponent<ImitatedGrab>();
        if (oldGrab)
            Undo.DestroyObjectImmediate(oldGrab);
    }

    private static void RemoveBakedComponents(GameObject root)
    {
        string[] keywords = { "PortableDynamicBone", "VRC", "NDMF", "Pipeline" };
        var components = root.GetComponentsInChildren<Component>(true);
        for (int i = components.Length - 1; i >= 0; i--)
        {
            var component = components[i];
            if (!component || component is Transform)
                continue;
            string typeName = component.GetType().FullName ?? component.GetType().Name;
            foreach (string keyword in keywords)
            {
                if (typeName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                Undo.DestroyObjectImmediate(component);
                break;
            }
        }
    }

    private void OnFocus()
    {
        GetCurrentVersion();
        Repaint();
    }

    private void OnProjectChange()
    {
        GetCurrentVersion();
        Repaint();
    }

    private static void GetCurrentVersion()
    {
        _currentVersion = null;
        _currentImitatedPhysicsVersion = null;
        foreach (var package in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
        {
            if (package.name == "neigerium.physicsconverter")
                _currentVersion = ReadLocalPackageVersion(package);
            else if (package.name == "neigerium.imitatedphysics")
                _currentImitatedPhysicsVersion = ReadLocalPackageVersion(package);
        }
    }

    private static PackageVersion ReadLocalPackageVersion(UnityEditor.PackageManager.PackageInfo package)
    {
        try
        {
            string path = Path.Combine(package.resolvedPath, "package.json");
            if (File.Exists(path))
            {
                var local = JsonUtility.FromJson<PackageVersion>(File.ReadAllText(path));
                if (local != null && !string.IsNullOrEmpty(local.version))
                    return local;
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Physics Converter: {package.name} のローカルバージョンを読み込めませんでした。{exception.Message}");
        }
        return new PackageVersion { name = package.name, displayName = package.displayName, version = package.version };
    }

    private static IEnumerator GetLatestVersion()
    {
        using (UnityWebRequest webRequest = UnityWebRequest.Get(_versionURL))
        {
            webRequest.timeout = 10;
            yield return webRequest.SendWebRequest();
            if (webRequest.result == UnityWebRequest.Result.Success)
            {
                var versionJson = webRequest.downloadHandler.text;
                //parse

                _latestVersion = JsonUtility.FromJson<PackageVersion>(versionJson);
            }
        }
        using (UnityWebRequest webRequest = UnityWebRequest.Get(_imitatedPhysicsVersionURL))
        {
            webRequest.timeout = 10;
            yield return webRequest.SendWebRequest();
            if (webRequest.result == UnityWebRequest.Result.Success)
            {
                var versionJson = webRequest.downloadHandler.text;
                //parse

                _latestImitatedPhysicsVersion = JsonUtility.FromJson<PackageVersion>(versionJson);
            }
        }

        foreach (var window in Resources.FindObjectsOfTypeAll<PhysicsConverterWindow>())
            window.Repaint();
    }

    // reference to
    // https://github.com/Unity-Technologies/EndlessRunnerSampleGame/blob/master/Assets/Scripts/CoroutineHandler.cs
    public class CoroutineHandler : MonoBehaviour
    {
        protected static CoroutineHandler m_Instance;
        public static CoroutineHandler Instance
        {
            get
            {
                if (m_Instance == null)
                {
                    var o = new GameObject("CoroutineHandler")
                    {
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    m_Instance = o.AddComponent<CoroutineHandler>();
                }
                return m_Instance;
            }
        }

        public void OnDisable()
        {
            if (m_Instance) Destroy(m_Instance.gameObject);
        }

        public static Coroutine StartStaticCoroutine(IEnumerator coroutine)
        {
            return Instance.StartCoroutine(coroutine);
        }
    }
}
