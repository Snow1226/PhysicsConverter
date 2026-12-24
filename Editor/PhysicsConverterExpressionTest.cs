using UnityEditor;
using UnityEngine;
using Control = ImitatedExpressionsMenu.Control;

public sealed partial class PhysicsConverterWindow
{
    [SerializeField] private ImitatedDescriptor expressionTarget;
    private bool testOpenedMenu;
    private bool showExpressionValues;
    private string expressionWarning;

    private static ImitatedDescriptor FindExpressionTarget(GameObject avatar)
        => avatar ? avatar.GetComponentInParent<ImitatedDescriptor>(true) : null;

    private void OnInspectorUpdate()
    {
        if (selectedSection == MainSection.ExpressionTest && EditorApplication.isPlaying)
            Repaint();
    }

    private void EndExpressionTest()
    {
        if (testOpenedMenu && expressionTarget && expressionTarget.IsInitialized)
            expressionTarget.CloseMenu();
        wantsMouseMove = false;
        testOpenedMenu = false;
        expressionWarning = null;
    }

    private void DrawExpressionTest()
    {
        wantsMouseMove = true;
        if (Event.current.type == EventType.MouseMove) Repaint();
        EditorGUILayout.LabelField("Expression Test", new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 },
            GUILayout.Height(28));
        using (new EditorGUILayout.HorizontalScope())
        {
            var next = (ImitatedDescriptor)EditorGUILayout.ObjectField("Target Avatar", expressionTarget,
                typeof(ImitatedDescriptor), true);
            var selected = FindExpressionTarget(Selection.activeGameObject);
            using (new EditorGUI.DisabledScope(!selected))
                if (GUILayout.Button("Use Selection", GUILayout.Width(94))) next = selected;
            if (next != expressionTarget)
            {
                EndExpressionTest();
                expressionTarget = next;
            }
        }

        var d = expressionTarget;
        if (!d || EditorUtility.IsPersistent(d) || !d.gameObject.scene.IsValid())
        {
            EditorGUILayout.HelpBox("Hierarchy から ImitatedDescriptor のあるアバターを指定してください。", MessageType.Info);
            return;
        }

        bool live = Application.IsPlaying(d) && d.isActiveAndEnabled && d.IsInitialized;
        if (!EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("Play Mode で表情を操作できます。Saved の値は再生終了後も保持されます。", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
                if (GUILayout.Button("Enter Play Mode", GUILayout.Height(26))) EditorApplication.EnterPlaymode();
        }
        else if (!live)
            EditorGUILayout.HelpBox("アバターと ImitatedDescriptor を有効にしてください。", MessageType.Warning);

        var menu = live ? d.CurrentMenu : d.expressionsMenu;
        if (!menu)
        {
            EditorGUILayout.HelpBox("Expressions Menu が設定されていません。", MessageType.Warning);
            return;
        }

        var puppet = live ? d.ActivePuppet : null;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (puppet != null)
                if (GUILayout.Button("‹ Back", EditorStyles.toolbarButton, GUILayout.Width(58)))
                {
                    d.Back();
                    expressionWarning = null;
                    GUIUtility.ExitGUI();
                }
            GUILayout.Label(puppet?.name ?? menu.name, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            GUILayout.Label(live ? "LIVE" : "Preview", EditorStyles.miniLabel);
        }

        if (puppet != null && puppet.AxisCount != 1) DrawTestPuppet(d, puppet);
        else if ((!live || menu == d.expressionsMenu) && (menu.controls == null || menu.controls.Count == 0))
            EditorGUILayout.HelpBox("メニューに項目がありません。", MessageType.Info);
        else DrawExpressionWheel(d, menu, live);
        if (expressionWarning != null) EditorGUILayout.HelpBox(expressionWarning, MessageType.Warning);
        if (!live || !d.expressionParameters || d.expressionParameters.parameters == null) return;
        showExpressionValues = EditorGUILayout.Foldout(showExpressionValues, "Expression Parameters", true);
        if (!showExpressionValues) return;
        foreach (var p in d.expressionParameters.parameters)
            if (p != null && !string.IsNullOrEmpty(p.name))
                EditorGUILayout.LabelField(p.name, $"{p.valueType}    {d.GetParameter(p.name):0.###}");
    }

    private static Vector2 WheelDirection(float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians));
    }

    private static int WheelHit(Vector2 offset, float radius, int count)
    {
        if (offset.magnitude > radius) return -1;
        if (offset.magnitude <= radius * .325f) return -1;
        float step = 360f / count;
        float angle = Mathf.Atan2(offset.x, -offset.y) * Mathf.Rad2Deg;
        return Mathf.FloorToInt(Mathf.Repeat(angle + step * .5f, 360f) / step) % count;
    }

    private void DrawExpressionWheel(ImitatedDescriptor d, ImitatedExpressionsMenu menu, bool live)
    {
        // The first sector of a submenu is navigation, outside the eight asset controls.
        int first = live && menu != d.expressionsMenu ? 1 : 0;
        int count = first + Mathf.Min(menu.controls?.Count ?? 0, ImitatedExpressionsMenu.MaxControls);
        float size = Mathf.Clamp(position.width - 38, 180, 480);
        var rect = GUILayoutUtility.GetRect(0, size + 12, GUILayout.ExpandWidth(true));
        float radius = Mathf.Min(size, rect.width) * .5f;
        Vector2 center = rect.center;
        float step = 360f / count;
        var e = Event.current;
        int hit = WheelHit(e.mousePosition - center, radius, count);
        bool onBack = first == 1 && hit == 0;
        Control hovered = hit >= first ? menu.controls[hit - first] : null;
        var radial = live ? d.ActivePuppet : null;
        if (e.type == EventType.Repaint)
        {
            var label = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = radius < 175 ? 11 : 13,
                clipping = TextClipping.Clip, padding = new RectOffset()
            };
            label.normal.textColor = Color.white;
            var dark = new Color(.075f, .095f, .14f);
            var blue = new Color(.15f, .44f, .82f);
            var activeColor = new Color(.06f, .47f, .43f);
            using (new Handles.DrawingScope(dark))
            {
                Handles.DrawSolidDisc(center, Vector3.forward, radius);
                for (int i = 0; i < count; ++i)
                {
                    if (i < first)
                    {
                        Handles.color = onBack ? blue : new Color(.26f, .33f, .45f);
                        Handles.DrawSolidArc(center, Vector3.forward, WheelDirection(-step * .5f + .55f),
                            step - 1.1f, radius - 2);
                        continue;
                    }
                    var c = menu.controls[i - first];
                    if (c == null) continue;
                    string key = c.parameter?.name;
                    bool active = live && !string.IsNullOrEmpty(key) && Mathf.Approximately(d.GetParameter(key), c.value);
                    Handles.color = hit == i ? blue : active ? activeColor : new Color(.18f, .22f, .3f);
                    Handles.DrawSolidArc(center, Vector3.forward, WheelDirection(step * (i - .5f) + .55f),
                        step - 1.1f, radius - 2);
                }
                Handles.color = dark;
                Handles.DrawSolidDisc(center, Vector3.forward, radius * .325f);
                Handles.color = new Color(.12f, .15f, .21f);
                Handles.DrawSolidDisc(center, Vector3.forward, radius * .31f);
            }

            for (int i = 0; i < count; ++i)
            {
                if (i < first)
                {
                    var top = center + WheelDirection(0) * (radius * .66f);
                    GUI.Label(new Rect(top.x - 30, top.y - 20, 60, 19), "↑", label);
                    GUI.Label(new Rect(top.x - 30, top.y, 60, 19), "Back", label);
                    continue;
                }
                var c = menu.controls[i - first];
                if (c == null || c == radial) continue;
                Vector2 p = center + WheelDirection(step * i) * (radius * .66f);
                float width = radius * (count > 6 ? .44f : .52f);
                float icon = Mathf.Min(42, radius * .19f);
                if (c.icon)
                    GUI.DrawTexture(new Rect(p.x - icon / 2, p.y - icon / 2 - 9, icon, icon), c.icon, ScaleMode.ScaleToFit);
                else
                    GUI.Label(new Rect(p.x - width / 2, p.y - 20, width, 19),
                        c.type == Control.ControlType.SubMenu ? "▶" : c.AxisCount > 0 ? "◎" :
                        c.type == Control.ControlType.Toggle ? "◇" : "●", label);
                string title = string.IsNullOrEmpty(c.name) ? c.type.ToString() : c.name;
                string shortName = title;
                while (shortName.Length > 1 && label.CalcSize(new GUIContent(shortName)).x > width)
                    shortName = shortName.Substring(0, shortName.Length - (shortName.EndsWith("…") ? 2 : 1)) + "…";
                GUI.Label(new Rect(p.x - width / 2, p.y + icon / 2 - 8, width, 19), shortName, label);
            }
            GUI.Label(new Rect(center.x - radius * .3f, center.y - 12, radius * .6f, 24),
                live ? "LIVE" : "Preview", label);
        }

        if (radial != null)
        {
            int sector = menu.controls.IndexOf(radial) + first;
            Vector2 dialCenter = center + WheelDirection(step * sector) * (radius * .66f);
            float dialRadius = Mathf.Min(52f, radius * Mathf.Min(.29f,
                .62f * Mathf.Sin(Mathf.PI / Mathf.Max(2, count))));
            string key = radial.subParameters[0]?.name;
            EditorGUI.BeginChangeCheck();
            float value = DrawRadial(dialCenter, dialRadius, Mathf.Clamp01(d.GetParameter(key)));
            bool changed = EditorGUI.EndChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{key}   {value:0.###}", EditorStyles.miniLabel);
                if (GUILayout.Button("Reset", GUILayout.Width(64))) { value = 0; changed = true; }
            }
            if (changed)
                expressionWarning = d.SetPuppet(new Vector2(value, 0)) ? null : "Sub Parameters を確認してください。";
        }

        bool clickable = live && (hovered != null || onBack);
        if (clickable && GUI.enabled && e.type == EventType.MouseDown && e.button == 0)
        {
            e.Use();
            if (radial != null) d.Back();
            bool ok = (hovered == radial && radial != null) || (onBack ? d.Back() : d.Activate(hit - first));
            if (ok && hovered != null && (hovered.type == Control.ControlType.SubMenu || hovered.AxisCount > 0))
                testOpenedMenu = true;
            expressionWarning = ok ? null : "パラメーター、リンク先、ボタンの実行状態を確認してください。";
            Repaint();
            GUIUtility.ExitGUI();
        }

        string info = "項目にカーソルを合わせると詳細を表示します。";
        if (onBack) info = "Back   ·   上の階層に戻る";
        else if (hovered != null)
        {
            string key = hovered.parameter?.name;
            info = $"{hovered.name}   ·   {hovered.type}";
            if (!string.IsNullOrEmpty(key)) info += live ? $"   ·   {key} = {d.GetParameter(key):0.###}" : $"   ·   {key}";
        }
        EditorGUILayout.LabelField(new GUIContent(info, info), EditorStyles.centeredGreyMiniLabel);
    }

    private float radialAngle;
    private float radialValue;

    private static float RadialDegrees(Vector2 offset)
        => Mathf.Repeat(Mathf.Atan2(offset.x, -offset.y) * Mathf.Rad2Deg, 360f);

    private float DrawRadial(Vector2 center, float radius, float value)
    {
        var rect = new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2);
        int id = GUIUtility.GetControlID("ExpressionRadial".GetHashCode(), FocusType.Passive, rect);
        var e = Event.current;
        var offset = e.mousePosition - center;
        float angle = RadialDegrees(offset);
        bool ring = offset.magnitude >= radius * .48f && offset.magnitude <= radius;
        if (ring) EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && ring && GUI.enabled:
                GUIUtility.hotControl = id;
                GUIUtility.keyboardControl = 0;
                radialAngle = angle;
                radialValue = angle / 360f;
                if (angle < .01f && value > .5f) radialValue = 1f;
                value = radialValue;
                GUI.changed = true;
                e.Use();
                Repaint();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == id:
                if (offset.magnitude > radius * .15f)
                {
                    radialValue = Mathf.Clamp01(radialValue + Mathf.DeltaAngle(radialAngle, angle) / 360f);
                    value = radialValue;
                    GUI.changed = true;
                }
                radialAngle = angle;
                e.Use();
                Repaint();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == id:
                GUIUtility.hotControl = 0;
                e.Use();
                break;
            case EventType.Repaint:
                using (new Handles.DrawingScope(new Color(.18f, .22f, .30f)))
                {
                    Handles.DrawSolidDisc(center, Vector3.forward, radius);
                    Handles.color = new Color(.15f, .48f, .9f);
                    Handles.DrawSolidArc(center, Vector3.forward, WheelDirection(0), value * 360f, radius);
                    Handles.color = new Color(.075f, .095f, .14f);
                    Handles.DrawSolidDisc(center, Vector3.forward, radius * .66f);
                    Handles.color = Color.white;
                    Handles.DrawSolidDisc(center + WheelDirection(value * 360f) * (radius * .83f),
                        Vector3.forward, radius * .065f);
                }
                var label = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = Mathf.Clamp(Mathf.RoundToInt(radius * .34f), 9, 16),
                    alignment = TextAnchor.MiddleCenter
                };
                label.normal.textColor = Color.white;
                GUI.Label(rect, $"{value * 100f:0}%", label);
                break;
        }
        return value;
    }

    private void DrawTestPuppet(ImitatedDescriptor d, Control c)
    {
        float Read(int index) => d.GetParameter(c.subParameters[index]?.name);
        if (c.subParameters == null || c.subParameters.Length < c.AxisCount) return;
        Vector2 input = c.AxisCount == 2
            ? new Vector2(Read(0), Read(1)) : new Vector2(Read(1) - Read(3), Read(0) - Read(2));
        EditorGUI.BeginChangeCheck();
        input.x = EditorGUILayout.Slider("X", input.x, -1, 1);
        input.y = EditorGUILayout.Slider("Y", input.y, -1, 1);
        bool changed = EditorGUI.EndChangeCheck();
        if (GUILayout.Button("Reset")) { input = Vector2.zero; changed = true; }
        if (changed) expressionWarning = d.SetPuppet(input) ? null : "Sub Parameters を確認してください。";
        for (int i = 0; i < c.AxisCount; i++)
            EditorGUILayout.LabelField(c.subParameters[i]?.name ?? "未設定", Read(i).ToString("0.###"));
    }
}