using nadena.dev.ndmf;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Networking;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using PhysBone = VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone;
using PhysBoneCollider = VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBoneCollider;
/*
#if UNITY_EDITOR
namespace Neigerium.PhysicsConverter.Editor
{
    public class AvatarConvertWindow : EditorWindow
    {
        private GameObject _targetAvatar;

        private GameObject _physicsSourceAvatar;
        private GameObject _physicsTargetAvatar;

        private bool _destroyObjectFoldOpen = true;
        private bool _magicaClothFoldOpen = true;
        private bool _magicaClothColliderFoldOpen = false;
        private Vector2 _convertWindowScrollPosition = Vector2.zero;
        private Vector2 _clothScrollPosition = Vector2.zero;
        private Vector2 _colliderScrollPosition = Vector2.zero;

        private List<MagicaCloth> _magicaClothList = new List<MagicaCloth>();
        private List<ColliderComponent> _magicaColliderList = new List<ColliderComponent>();

        private bool _invokeChange = false;
        private bool _isPlaying = false;

        [SerializeField] public List<DestroyCondition> conditions = new List<DestroyCondition>();
        private GameObject _prevTarget;
        private Vector2 _destroyListScrollPosition = Vector2.zero;

        private bool _stateIsConvertAndExport = false;
        private bool _convertPhysicsOnly = false;
        private bool _notConvertInactivePB = false;
        private bool _ignoreTransformConvert = false;

        private const string _versionURL = "https://raw.githubusercontent.com/Snow1226/PhysicsConverter/refs/heads/main/package.json";
        private static PhysicsConverterVersion _currentVersion;
        private static PhysicsConverterVersion _latestVersion;

        [MenuItem("Tools/Neigerium/Physics Converter")]
        public static void Init()
        {
            var window = GetWindow<AvatarConvertWindow>("Physics Converter");
            GetCurrentVersion();
            CoroutineHandler.StartStaticCoroutine(GetLatestVersion());

        }

        private void OnEnable()
        {
            _invokeChange = true;
        }

        private void Update()
        {
            var playmode = EditorApplication.isPlaying;
            if(playmode != _isPlaying)
            {
                _invokeChange = true;
                _isPlaying = playmode;
            }
        }

        private void OnGUI()
        {
            using(new GUILayout.VerticalScope())
            {
                // Version Section
                using (new GUILayout.VerticalScope())
                {
                    if(_currentVersion != null)
                    {
                        if (_latestVersion != null)
                        {
                            if (_currentVersion.version != _latestVersion.version)
                            {
                                GUIStyle style = new GUIStyle(EditorStyles.label);
                                style.normal.textColor = Color.red;
                                EditorGUILayout.LabelField($"Current Version : {_currentVersion.version} => Latest Version : {_latestVersion.version}", style);
                            }
                            else
                                EditorGUILayout.LabelField($"Current Version : {_currentVersion.version}");
                        }
                        else
                        {
                            CoroutineHandler.StartStaticCoroutine(GetLatestVersion());
                        }
                        EditorGUILayout.Space(10);
                    }
                    else
                        GetCurrentVersion();

                }

                _convertWindowScrollPosition = EditorGUILayout.BeginScrollView(_convertWindowScrollPosition);
                //////////////////////////////////////////////////////////////////////////////////////////
                // for VMC
                GUILayout.Label("Avatar Convert ( for VirtualMotionCapture Mod )", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope(GUI.skin.box))
                {
                    EditorGUILayout.LabelField("Target Avatar");
                    var allowSceneObjects = !EditorUtility.IsPersistent(_targetAvatar);

                    EditorGUI.BeginChangeCheck();
                    _targetAvatar = (GameObject)EditorGUILayout.ObjectField(_targetAvatar, typeof(GameObject), allowSceneObjects);
                    if (EditorGUI.EndChangeCheck() || _invokeChange)
                    {
                        _magicaClothList.Clear();
                        _magicaColliderList.Clear();

                        if (_targetAvatar != null && _targetAvatar.GetComponent<VRCAvatarDescriptor>() == null)
                        {
                            var clothList = _targetAvatar.GetComponentsInChildren<MagicaCloth>(true);
                            _magicaClothList.AddRange(clothList);

                            var colliderList = _targetAvatar.GetComponentsInChildren<ColliderComponent>(true);
                            _magicaColliderList.AddRange(colliderList);
                        }
                        if (_targetAvatar != null && _targetAvatar != _prevTarget)
                        {
                            var animator = _targetAvatar.GetComponent<Animator>();
                            if (animator != null)
                            {
                                var armature = animator.GetBoneTransform(HumanBodyBones.Hips).parent;
                                if (armature != null)
                                {
                                    conditions.Clear();
                                    foreach (Transform t in _targetAvatar.transform)
                                    {
                                        if (t != armature)
                                        {
                                            conditions.Add(new DestroyCondition()
                                            {
                                                IsDestroy = false,
                                                ObjectName = t.gameObject.name
                                            });
                                        }
                                    }
                                }
                            }
                            _prevTarget = _targetAvatar;
                        }
                        _invokeChange = false;
                    }
                }

                if (_targetAvatar != null)
                {
                    if (_targetAvatar.GetComponent<VRCAvatarDescriptor>() != null)
                    {
                        using (new EditorGUILayout.HorizontalScope(GUI.skin.box))
                        {
                            if (_stateIsConvertAndExport)
                            {
                                GUI.backgroundColor = new Color(0.5f, 0.5f, 1f);
                                if (GUILayout.Button("Convert & Export"))
                                    _stateIsConvertAndExport = true;
                                GUI.backgroundColor = Color.white;
                                if (GUILayout.Button("Convert Physics"))
                                    _stateIsConvertAndExport = false;
                            }
                            else
                            {
                                GUI.backgroundColor = Color.white;
                                if (GUILayout.Button("Convert & Export"))
                                    _stateIsConvertAndExport = true;
                                GUI.backgroundColor = new Color(0.5f, 0.5f, 1f);
                                if (GUILayout.Button("Convert Physics"))
                                    _stateIsConvertAndExport = false;
                                GUI.backgroundColor = Color.white;
                            }
                        }

                        EditorGUILayout.Space();

                        if (_stateIsConvertAndExport)
                        {
                            if (GUILayout.Button("\nConvert & Export Avatar\n"))
                            {
                                var exportpath = EditorUtility.SaveFilePanel("VMCMod Avatar Save", "", _targetAvatar.name, "avatar");

                                var bakedAvatar = BakeModularAvatar(_targetAvatar);
                                var convertAvatar = ConvertAvatar(bakedAvatar);
                                SaveAvatar(convertAvatar, exportpath);

                                DestroyImmediate(convertAvatar);
                                DestroyImmediate(bakedAvatar);
                            }
                        }
                        else
                        {
                            if (GUILayout.Button("\nConvert Avatar\n"))
                            {
                                if (!_convertPhysicsOnly)
                                {
                                    var bakedAvatar = BakeModularAvatar(_targetAvatar);
                                    _targetAvatar = ConvertAvatar(bakedAvatar);
                                    DestroyImmediate(bakedAvatar);
                                }
                                else
                                {
                                    _targetAvatar = ConvertPhysicsOnly(_targetAvatar);
                                }
                                _invokeChange = true;

                            }
                        }


                        EditorGUILayout.Space();

                        using (new EditorGUILayout.VerticalScope())
                        {
                            EditorGUILayout.LabelField("Convert Setting");

                            if (!_stateIsConvertAndExport)
                            {
                                using (new EditorGUILayout.HorizontalScope())
                                {
                                    _convertPhysicsOnly = EditorGUILayout.Toggle(_convertPhysicsOnly, GUILayout.Width(60));
                                    EditorGUILayout.LabelField("Convert Physics Only");
                                }
                                EditorGUILayout.HelpBox("This does not run BakeAvatar on ModularAvatar or remove unnecessary components.\nModularAvatarのBakeAvatarの実行と、不要なコンポーネントの削除を行いません。", MessageType.Info);
                            }

                            EditorGUILayout.Space();

                            using (new EditorGUILayout.HorizontalScope())
                            {
                                _notConvertInactivePB = EditorGUILayout.Toggle(_notConvertInactivePB, GUILayout.Width(60));
                                EditorGUILayout.LabelField("Not Convert Inactive Physbone");
                            }
                            EditorGUILayout.HelpBox("If you check this box, inactive Physbone objects will be deleted without being converted.\nチェックをいれると非アクティブなPhysboneは変換せず削除されます。", MessageType.Info);

                            EditorGUILayout.Space();

                            using (new EditorGUILayout.HorizontalScope())
                            {
                                _ignoreTransformConvert = EditorGUILayout.Toggle(_ignoreTransformConvert, GUILayout.Width(60));
                                EditorGUILayout.LabelField("Convert IgnoreTransform");
                            }
                            EditorGUILayout.HelpBox("This performs the IgnoreTransform operation in Physbone.\nPhysboneのIgnoreTransformの処理を行います。", MessageType.Info);


                            EditorGUILayout.Space();

                            if((!_convertPhysicsOnly && !_stateIsConvertAndExport) || _stateIsConvertAndExport)
                            {
                                _destroyObjectFoldOpen = EditorGUILayout.Foldout(_destroyObjectFoldOpen, "DestroyObject Setting");

                                EditorGUILayout.HelpBox("Checking the boxes for unnecessary objects that won't work after conversion, such as VRChat gimmicks, will delete them during the conversion process.\nVRC用ギミック等、変換後に動作しない不要なオブジェクトにチェックを入れると変換時に削除します。", MessageType.Info);

                                if (_destroyObjectFoldOpen)
                                {
                                    using (new EditorGUILayout.VerticalScope(GUI.skin.box, GUILayout.Height(300)))
                                    {
                                        using (new EditorGUILayout.HorizontalScope())
                                        {
                                            EditorGUILayout.LabelField("Destroy", GUILayout.Width(60));
                                            EditorGUILayout.LabelField("Object Name");
                                        }

                                        _destroyListScrollPosition = EditorGUILayout.BeginScrollView(_destroyListScrollPosition);

                                        bool odd = false;
                                        foreach (var condition in conditions)
                                        {
                                            if(odd)
                                                GUI.backgroundColor = new Color(0.4f, 0.4f, 0.6f);
                                            else
                                                GUI.backgroundColor = Color.white;
                                            using (new EditorGUILayout.HorizontalScope(GUI.skin.box))
                                            {
                                                GUI.backgroundColor = Color.white;
                                                condition.IsDestroy = EditorGUILayout.Toggle(condition.IsDestroy, GUILayout.Width(60));
                                                EditorGUILayout.LabelField(condition.ObjectName);
                                            }
                                            GUI.backgroundColor = Color.white;
                                            odd = !odd;
                                        }

                                        EditorGUILayout.EndScrollView();
                                    }
                                }

                            }
                        }
                    }
                    else if (_targetAvatar.GetComponent<VRCAvatarDescriptor>() == null)
                    {
                        if (GUILayout.Button("\nExport Avatar\n"))
                        {
                            SaveAvatar(_targetAvatar);
                        }

                        _magicaClothFoldOpen = EditorGUILayout.Foldout(_magicaClothFoldOpen, "MagicaClothV2 Component");
                        if (_magicaClothFoldOpen)
                        {
                            //EditorGUILayout.LabelField("MagicaClothV2 Component");
                            using (new GUILayout.HorizontalScope())
                            {
                                using (new GUILayout.VerticalScope(GUILayout.Height(300)))
                                {
                                    EditorGUILayout.LabelField("Cloth");
                                    _clothScrollPosition = EditorGUILayout.BeginScrollView(_clothScrollPosition);
                                    foreach (var cloth in _magicaClothList)
                                    {
                                        using(new EditorGUILayout.HorizontalScope(GUI.skin.box))
                                        {
                                            EditorGUILayout.ObjectField(cloth, typeof(MagicaCloth), true);
                                            if (GUILayout.Button("Select", GUILayout.Width(120)))
                                            {
                                                Selection.activeGameObject = cloth.gameObject;
                                            }
                                            if (GUILayout.Button("Fix Shake", GUILayout.Width(120)))
                                            {
                                                var roots = cloth.SerializeData.rootBones;
                                                List<Transform> newRoots = new List<Transform>();
                                                foreach (var root in roots)
                                                    if (root != null)
                                                        foreach (Transform t in root.transform)
                                                            if (t != null)
                                                                newRoots.Add(t);
                                                cloth.SerializeData.rootBones = newRoots;

                                            }
                                        }
                                    }

                                    EditorGUILayout.EndScrollView();
                                }
                            }
                        }
                        _magicaClothColliderFoldOpen = EditorGUILayout.Foldout(_magicaClothColliderFoldOpen, "MagicaClothV2 Collider Component");
                        if (_magicaClothColliderFoldOpen)
                        {
                            using (new GUILayout.HorizontalScope())
                            {
                                using (new GUILayout.VerticalScope(GUILayout.Height(300)))
                                {
                                    EditorGUILayout.LabelField("Collider");
                                    _colliderScrollPosition = EditorGUILayout.BeginScrollView(_colliderScrollPosition);
                                    foreach (var collider in _magicaColliderList)
                                    {
                                        EditorGUILayout.ObjectField(collider, typeof(ColliderComponent), true);
                                    }

                                    EditorGUILayout.EndScrollView();

                                }
                            }
                        }
                    }
                }
                else
                {
                    GUIStyle style = new GUIStyle(EditorStyles.label);
                    style.wordWrap = true;
                    EditorGUILayout.LabelField("Enter Avatar object with  \"VRC Avatar Descriptor\" in \"Target Avatar\".", style);
                }
                GUILayout.EndScrollView();

            }
        }
        private GameObject BakeModularAvatar(GameObject baseAvatar)
        {
            GameObject cloneAvatar = GameObject.Instantiate(baseAvatar);
            GameObject bakedAvatar = null;
            //bool enableBake = false;

            // 不要オブジェクトの削除
            try
            {
                // foreach(transform in RootObject.transform)ではリストされない子オブジェクトがいる？
                var childrens = new Transform[cloneAvatar.transform.childCount];
                for (int i = 0; i < childrens.Length; i++)
                    childrens[i] = cloneAvatar.transform.GetChild(i);

                foreach (Transform t in childrens)
                {
                    if (t != null)
                    {
                        foreach (DestroyCondition condition in conditions)
                        {
                            if (condition.IsDestroy)
                            {
                                Debug.Log($"Clone Object : {t.gameObject.name} / DestroyCondition {condition.ObjectName}");
                                if (t.gameObject.name == condition.ObjectName)
                                {
                                    GameObject.DestroyImmediate(t.gameObject);
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"Destroy Object exception {e}");
            }

            // ManualBake
            bakedAvatar = AvatarProcessor.ManualProcessAvatar(cloneAvatar,nadena.dev.ndmf.platform.AmbientPlatform.DefaultPlatform);
            bakedAvatar.transform.transform.position = Vector3.zero;
            bakedAvatar.name = baseAvatar.name;
            GameObject.DestroyImmediate(cloneAvatar);

            return bakedAvatar;
        }


        private GameObject ConvertAvatar(GameObject baseAvatar)
        {
            if (baseAvatar == null) return null;

            var converter = new ConvertPhysics();
            converter.ConvertIgnoreTransform = _ignoreTransformConvert;
            converter.SkipConvertInactiveObject = _notConvertInactivePB;

            var cloneAvatar = GameObject.Instantiate(baseAvatar);
            cloneAvatar.name = baseAvatar.name + "(Convert)";
            cloneAvatar.SetActive(true);

            var avatarColliders = converter.ConvertAvatarColliders(cloneAvatar);
            if(avatarColliders == null)
                Debug.LogWarning("No colliders found in the avatar. Please check if the avatar has colliders or if they are properly set up.");
            var colliders = converter.ConvertColliders<PhysBoneCollider>(cloneAvatar);
            converter.ConvertComponennts<PhysBone>(cloneAvatar, colliders, avatarColliders);

            converter.ConvertComponennts<PhysBoneCollider>(cloneAvatar);
            converter.ConvertComponennts<VRCRotationConstraint>(cloneAvatar);
            converter.ConvertComponennts<VRCPositionConstraint>(cloneAvatar);
            converter.ConvertComponennts<VRCParentConstraint>(cloneAvatar);
            converter.ConvertComponennts<VRCScaleConstraint>(cloneAvatar);

            var comps = cloneAvatar.GetComponentsInChildren<Behaviour>(true);
            var destroyList = new string[] { "PortableDynamicBone", "VRC", "NDMF", "Pipeline" };
            foreach (var comp in comps)
            {
                foreach (string d in destroyList)
                {
                    if (comp.GetType().Name.ToLower().Contains(d.ToLower()))
                        GameObject.DestroyImmediate(comp);
                }
            }
            return cloneAvatar;
        }

        private GameObject ConvertPhysicsOnly(GameObject baseAvatar)
        {
            if (baseAvatar == null) return null;

            var converter = new ConvertPhysics();

            var cloneAvatar = GameObject.Instantiate(baseAvatar);
            cloneAvatar.name = baseAvatar.name + "(Convert)";
            cloneAvatar.SetActive(true);

            var avatarColliders = converter.ConvertAvatarColliders(cloneAvatar);
            if(avatarColliders == null)
                Debug.LogWarning("No colliders found in the avatar. Please check if the avatar has colliders or if they are properly set up.");
            var colliders = converter.ConvertColliders<PhysBoneCollider>(cloneAvatar);
            converter.ConvertComponennts<PhysBone>(cloneAvatar, colliders, avatarColliders);

            converter.ConvertComponennts<PhysBoneCollider>(cloneAvatar);
            converter.ConvertComponennts<VRCRotationConstraint>(cloneAvatar);

            return cloneAvatar;
        }

        private void SaveAvatar(GameObject avatar, string path = "")
        {
            string exportpath;
            if (string.IsNullOrEmpty(path))
                exportpath = EditorUtility.SaveFilePanel("VMCMod Avatar Save", "", avatar.name, "avatar");
            else
                exportpath = path;


            if (!string.IsNullOrEmpty(exportpath))
            {
                var instance = GameObject.Instantiate(avatar);
                instance.name = avatar.name;
                instance.transform.position = avatar.transform.position;

                Animator animator = instance.GetComponent<Animator>();
                if (animator != null)
                    animator.runtimeAnimatorController = null;

                string localPath = "Assets/" + avatar.name + ".prefab";
                PrefabUtility.SaveAsPrefabAssetAndConnect(instance, localPath, InteractionMode.UserAction);

                AssetBundleBuild[] assetbundleMap = new AssetBundleBuild[1];
                assetbundleMap[0].assetBundleName = Path.GetFileName(exportpath);
                assetbundleMap[0].assetNames = new string[] { localPath };

                string outputPath = $"{Application.temporaryCachePath}/{Path.GetRandomFileName()}";
                Directory.CreateDirectory(outputPath);
                if (BuildPipeline.BuildAssetBundles(outputPath, assetbundleMap, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows))
                {
                    if (File.Exists(exportpath)) File.Delete(exportpath);
                    File.Copy(outputPath + "/" + assetbundleMap[0].assetBundleName, exportpath);
                    Directory.Delete(Application.temporaryCachePath, true);
                }

                GameObject.DestroyImmediate(instance);
                File.Delete(localPath);
                AssetDatabase.Refresh();
                UnityEditor.EditorUtility.DisplayDialog("VMCMod Avatar Save", "Avatar出力完了", "OK");
            }
        }

        private static void GetCurrentVersion()
        {
            var packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            foreach (var package in packages)
            {
                if (package.name == "neigerium.physicsconverter")
                {
                    _currentVersion = new PhysicsConverterVersion()
                    {
                        name = package.name,
                        displayName = package.displayName,
                        version = package.version
                    };
                    break;
                }
            }
        }

        private static IEnumerator GetLatestVersion()
        {
            using (UnityWebRequest webRequest = UnityWebRequest.Get(_versionURL))
            {
                yield return webRequest.SendWebRequest();
                if (webRequest.result != UnityWebRequest.Result.ConnectionError)
                {
                    var versionJson = webRequest.downloadHandler.text;
                    //parse
                    Debug.Log(versionJson);
                    _latestVersion = JsonUtility.FromJson<PhysicsConverterVersion>(versionJson);
                }
            }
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
}
#endif
*/