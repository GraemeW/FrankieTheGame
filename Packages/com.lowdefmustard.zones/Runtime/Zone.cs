using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using LowDefMustard.Core;
using LowDefMustard.Utils;
using LowDefMustard.Localization;

namespace LowDefMustard.Zones
{
    [CreateAssetMenu(fileName = "New Zone", menuName = "Essential/New Zone", order = 24)]
    public partial class Zone : ScriptableObject, ISerializationCallbackReceiver, IAddressablesCache, ILocalizableCore
    {
        // Note:  Internal fields/methods for test visibility
        
        // Tunables
        [Header("Zone Properties")]
        [SerializeField][SimpleLocalizedString(false)] private LocalizedString localizedDisplayName;
        [SerializeField] internal SceneReference sceneReference;
        [SerializeField] private bool updateMap = false;
        [SerializeField] internal AssetReferenceAudioClip zoneAudio; // Loaded on demand (BackgroundMusic)
        [SerializeField] private bool isZoneAudioLooping = true;

        // Field References
        public const string sceneReferenceField = nameof(sceneReference);

        // Const / Static UI Tunables
#if UNITY_EDITOR
        [NoAutoStaticsCleanup] private static readonly Vector2 _defaultNodeOffset = new(100f, 25f);
        private const int _defaultNodeWidth = 350;
        private const int _defaultNodeHeight = 125;
        private const float _defaultZoneNodeGroupWidth = 250f;
        private const float _defaultZoneNodeGroupHeight = 100f;
        private const float _zoneGroupRectCheckRatio = 0.5f;
#endif
        
        // State
        [HideInInspector][SerializeField] private string cachedName = "";
        public string iCachedName { get => cachedName; set => cachedName = value; }
        [HideInInspector][SerializeField] private List<ZoneNode> zoneNodes = new();
        [HideInInspector][SerializeField] private List<ZoneNodeGroup> zoneNodeGroups = new();
#if UNITY_EDITOR
        private Dictionary<string, ZoneNode> nodeEditorLookup = new();
#endif

        [AutoStaticsCleanup] private static AddressablesLookupCache<Zone> _cache = new(LDMLogCategory.Zones, nameof(Zone), zone => zone.name, zone => zone.GetSceneReference().SceneName);
        
        #region AddressablesCaching
        public static IAddressablesCacheLifecycle addressablesCache => _cache;
        public static Zone GetFromName(string zoneName) => _cache.Get(zoneName);

        public static Zone GetFromSceneName(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName)) { return null; }

            Zone zone = _cache.GetBySecondaryKey(sceneName);
            LDMLog.Info(LDMLogCategory.Zones, zone != null ? $"Found zone '{zone.name}' for scene '{sceneName}'." : $"No zone found for scene '{sceneName}'.");
            return zone;
        }

        public static Zone GetFromSceneGuid(string sceneGuid)
        {
            if (string.IsNullOrWhiteSpace(sceneGuid)) { return null; }

            Zone zone = _cache.GetAll().Values.FirstOrDefault(candidate => candidate != null && candidate.GetSceneReference().TryGetSceneGuid(out string candidateSceneGuid) && candidateSceneGuid == sceneGuid);
            LDMLog.Info(LDMLogCategory.Zones, zone != null ? $"Found zone '{zone.name}' for scene GUID '{sceneGuid}'." : $"No zone found for scene GUID '{sceneGuid}'.");
            return zone;
        }

        // Tests:  seed / inspect the lookups directly (a seeded lookup counts as built)
        internal static Dictionary<string, Zone> zoneLookupCache => _cache.lookup;
        internal static Dictionary<string, Zone> sceneNameCache => _cache.secondaryLookup;
        internal static void SeedCache(Dictionary<string, Zone> zoneLookup, Dictionary<string, Zone> sceneLookup) => _cache.Seed(zoneLookup, sceneLookup);
        internal static void AddZoneToCache(Zone zone) => _cache.Add(zone);
        #endregion

        #region UnityMethods
        private void Awake()
        {
#if UNITY_EDITOR
            // Deprecated Approach:
            // CreateRootNodeIfMissing();
            
            // Note:  We now make in ZoneEditor due to some intricacies in how Unity calls Awake on ScriptableObjects in Editor vs. the serialization callback
            // If doing this in Awake(), the root node gets made and then killed by the time serialization occurs
#endif
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            nodeEditorLookup = new Dictionary<string, ZoneNode>();
            foreach (ZoneNode zoneNode in zoneNodes)
            {
                nodeEditorLookup.Add(zoneNode.name, zoneNode);
            }
#endif
        }
        #endregion

        #region Getters
        public SceneReference GetSceneReference() => sceneReference;
        public AssetReferenceAudioClip GetZoneAudio() => zoneAudio;
        public bool IsZoneAudioLooping() => isZoneAudioLooping;
        public bool ShouldUpdateMap() => updateMap;
        public IEnumerable<ZoneNode> GetAllNodes() => zoneNodes;
        public ZoneNode GetRootNode() => zoneNodes.Count > 0 ? zoneNodes[0] : null; // New zones are empty until opened in the editor
        public static bool IsRelated(ZoneNode parentNode, ZoneNode childNode) => parentNode.GetChildren() != null && parentNode.GetChildren().Contains(childNode.name);
        public ZoneNode GetNodeFromID(string zoneNodeName) => zoneNodes.FirstOrDefault(zoneNode => zoneNode.name == zoneNodeName);
        Enum ILocalizableCore.localizationTableTypeValue => LocalizableClassTableTypeRegistry.GetTableType(GetType());

        public List<TableEntryReference> GetLocalizationEntries()
        {
            var entries = new List<TableEntryReference> { localizedDisplayName.TableEntryReference };
            foreach (ZoneNode zoneNode in zoneNodes.Where(zoneNode => zoneNode != null))
            {
                entries.AddRange(zoneNode.GetLocalizationEntries());
            }
            return entries;
        }
        
        public List<(string propertyName, LocalizedString localizedString, bool setToName)> GetPropertyLinkedLocalizationEntries()
        {
            return new List<(string propertyName, LocalizedString localizedString, bool setToName)>
            {
                (nameof(localizedDisplayName), localizedDisplayName, true)
            };
        }
        public bool preventLocalizationForTests { get; set; } = false;
        #endregion
        
#if UNITY_EDITOR
        #region StandardEditorMethods
        [ContextMenu("Match Zone Name to Scene")]
        public void ForceUpdateZoneNameToMatchScene()
        {
            // Ensure Zone name always matches scene name exactly
            var path = AssetDatabase.GetAssetPath(this);
            AssetDatabase.RenameAsset(path, sceneReference.SceneName);
            name = sceneReference.SceneName;
        }
        
        public IEnumerable<ZoneNode> GetAllChildren(ZoneNode parentNode)
        {
            if (parentNode == null || parentNode.GetChildren() == null || parentNode.GetChildren().Count == 0) { yield break; }
            foreach (var childUniqueID in parentNode.GetChildren().Where(childUniqueID => nodeEditorLookup.ContainsKey(childUniqueID)))
            {
                yield return nodeEditorLookup[childUniqueID];
            }
        }
        
        private ZoneNode CreateNode()
        {
            var zoneNode = CreateInstance<ZoneNode>();
            if (preventLocalizationForTests) { zoneNode.preventLocalizationForTests = true; }
            Undo.RegisterCreatedObjectUndo(zoneNode, "Created Zone Node Object");
            zoneNode.Initialize(_defaultNodeWidth, _defaultNodeHeight);
            zoneNode.SetZoneName(name);
            zoneNode.SetNodeID(Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture));

            Undo.RecordObject(this, "Add Zone Node");
            zoneNodes.Add(zoneNode);

            return zoneNode;
        }

        public ZoneNode CreateChildNode(ZoneNode parentNode)
        {
            if (parentNode == null) { return null; }

            ZoneNode childNode = CreateNode();
            parentNode.AddChild(childNode.name);

            var offsetPosition = new Vector2(parentNode.GetRect().xMax + _defaultNodeOffset.x,
                parentNode.GetRect().yMin + (parentNode.GetRect().height + _defaultNodeOffset.y) * (parentNode.GetChildren().Count - 1)); // Offset position by 1 since child just added
            childNode.SetPosition(offsetPosition);

            OnValidate();
            return childNode;
        }

        public void CreateRootNodeIfMissing()
        {
            if (zoneNodes.Count > 0) return;
            CreateNode();
            OnValidate();
        }

        public void DeleteNode(ZoneNode nodeToDelete)
        {
            if (nodeToDelete == null) { return; }

            Undo.RecordObject(this, "Delete Zone Node");
            nodeToDelete.DeleteLocalizationEntries();
            zoneNodes.Remove(nodeToDelete);
            CleanDanglingChildren(nodeToDelete);
            RemoveNodeFromAllGroups(nodeToDelete.GetNodeID());
            OnValidate();

            Undo.DestroyObjectImmediate(nodeToDelete);
        }
        public void UpdateNodeID(string oldNodeID, string newNodeID)
        {
            foreach (ZoneNode zoneNode in zoneNodes.Where(zoneNode => zoneNode.GetChildren() != null))
            {
                zoneNode.UpdateChildNodeID(oldNodeID, newNodeID);
            }
            foreach (ZoneNodeGroup group in zoneNodeGroups.Where(group => group.ContainsNodeID(oldNodeID)))
            {
                group.RemoveNodeID(oldNodeID);
                group.AddNodeID(newNodeID);
            }
            OnValidate();
        }

        public void ToggleRelation(ZoneNode parentNode, ZoneNode childNode)
        {
            if (IsRelated(parentNode, childNode))
            {
                parentNode.RemoveChild(childNode.name);
            }
            else
            {
                parentNode.AddChild(childNode.name);
            }
            OnValidate();
        }
        
        private void CleanDanglingChildren(ZoneNode nodeToDelete)
        {
            foreach (ZoneNode zoneNode in zoneNodes)
            {
                zoneNode.RemoveChild(nodeToDelete.name);
            }
        }
        
        public void TriggerOnRename()
        {
            foreach (ZoneNode zoneNode in zoneNodes)
            {
                zoneNode.SetZoneName(name);
            }
        }
        #endregion
        
        #region NodeGroupMethods
        public IEnumerable<ZoneNodeGroup> GetAllGroups() => zoneNodeGroups;

        public ZoneNodeGroup CreateZoneNodeGroup(Vector2 position)
        {
            Undo.RecordObject(this, "Create Zone Node Group");
            var group = new ZoneNodeGroup(name);
            group.SetRect(new Rect(position, new Vector2(_defaultZoneNodeGroupWidth, _defaultZoneNodeGroupHeight)));
            zoneNodeGroups.Add(group);
            EditorUtility.SetDirty(this);
            return group;
        }

        public void DeleteGroup(ZoneNodeGroup zoneNodeGroup)
        {
            Undo.RecordObject(this, "Delete Zone Node Group");
            zoneNodeGroups.Remove(zoneNodeGroup);
            EditorUtility.SetDirty(this);
        }

        public void SetGroupRect(ZoneNodeGroup zoneNodeGroup, Rect rect)
        {
            Undo.RecordObject(this, "Move Zone Node Group");
            zoneNodeGroup.SetRect(rect);
            EditorUtility.SetDirty(this);
        }
        
        public void UpdateGroupsForNodeMove(ZoneNode movedNode)
        {
            Rect nodeRect = movedNode.GetRect();
            var checkRect = new Rect(0f, 0f, nodeRect.width * _zoneGroupRectCheckRatio, nodeRect.height * _zoneGroupRectCheckRatio) { center = nodeRect.center };
            bool changed = false;

            foreach (ZoneNodeGroup zoneNodeGroup in zoneNodeGroups)
            {
                if (!zoneNodeGroup.ContainsNodeID(movedNode.GetNodeID())) { continue; }
                if (zoneNodeGroup.GetRect().Overlaps(checkRect)) { continue; }

                if (!changed) { Undo.RecordObject(this, "Update Zone Node Group"); }
                changed = true;
                zoneNodeGroup.RemoveNodeID(movedNode.GetNodeID());
                zoneNodeGroup.RecomputeGroupRect();
            }
            
            foreach (ZoneNodeGroup zoneNodeGroup in zoneNodeGroups)
            {
                if (zoneNodeGroup.ContainsNodeID(movedNode.GetNodeID())) { continue; }
                if (!zoneNodeGroup.GetRect().Overlaps(checkRect)) { continue; }

                if (!changed) { Undo.RecordObject(this, "Update Zone Node Group"); }
                changed = true;
                zoneNodeGroup.AddNodeID(movedNode.GetNodeID());
                zoneNodeGroup.RecomputeGroupRect();
                break;
            }

            if (changed) { EditorUtility.SetDirty(this); }
        }

        private void RemoveNodeFromAllGroups(string nodeID)
        {
            foreach (ZoneNodeGroup zoneNodeGroup in zoneNodeGroups)
            {
                if (!zoneNodeGroup.ContainsNodeID(nodeID)) { continue; }
                zoneNodeGroup.RemoveNodeID(nodeID);
                zoneNodeGroup.RecomputeGroupRect();
            }
        }
        #endregion
#endif

        #region SerializationInterface
        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
#if UNITY_EDITOR
            if (AssetDatabase.GetAssetPath(this) == "") { return; }

            sceneReference.SyncSceneGuidFromAsset();
            if (sceneReference.IsSet() && name != sceneReference.SceneName)
            {
                LDMLog.Warning(LDMLogCategory.Zones, $"Zone name '{name}' does not match its scene '{sceneReference.SceneName}'. Use the Zone context menu > Match Zone Name to Scene.");
            }
            
            foreach (ZoneNode zoneNode in GetAllNodes())
            {
                if (AssetDatabase.GetAssetPath(zoneNode) == "")
                {
                    AssetDatabase.AddObjectToAsset(zoneNode, this);
                }
            }
#endif
        }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            // Unused, required for interface
        }
        #endregion
    }
}
