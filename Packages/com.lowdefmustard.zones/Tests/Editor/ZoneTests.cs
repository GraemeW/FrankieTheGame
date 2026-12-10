using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Utils;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class ZoneTests
    {
        // Tested:
        //  - Getters + defaults (scene reference, audio, looping, update map)
        //  - Nodes - root node creation (once), child creation, relations (IsRelated / ToggleRelation), delete (cleans dangling children), ID rename into children + groups
        //  - Groups - create (default size), delete, SetGroupRect;  GetLocalizationEntries includes each node's
        // Not Tested:
        //  - ForceUpdateZoneNameToMatchScene - low value, renames assets
        //  - OnBeforeSerialize / Addressables cache / UpdateGroupsForNodeMove - see their own test classes

        // State
        private readonly TestObjectTracker tracker = new();
        private Zone zone;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ZoneNode node in zone.GetAllNodes()) { Object.DestroyImmediate(node); } // The zone's own nodes ~ before the zone goes
            tracker.DestroyAll();
        }
        #endregion

        #region Tests
        [Test]
        public void GetSceneReference_ReturnsSeededValue()
        {
            zone.sceneReference = "MyScene";

            Assert.AreEqual("MyScene", zone.GetSceneReference().SceneName);
        }

        [Test]
        public void IsZoneAudioLooping_DefaultsTrue()
        {
            Assert.IsTrue(zone.IsZoneAudioLooping());
        }

        [Test]
        public void ShouldUpdateMap_DefaultsFalse()
        {
            Assert.IsFalse(zone.ShouldUpdateMap());
        }

        [Test]
        public void GetZoneAudio_ReturnsSeededReference()
        {
            var zoneAudio = new AssetReferenceAudioClip("0123456789abcdef0123456789abcdef");
            zone.zoneAudio = zoneAudio;

            Assert.AreSame(zoneAudio, zone.GetZoneAudio());
        }

        [Test]
        public void GetRootNode_NoNodes_Null()
        {
            Assert.IsNull(zone.GetRootNode());
        }

        [Test]
        public void CreateRootNodeIfMissing_CreatesSingleNode()
        {
            zone.CreateRootNodeIfMissing();

            Assert.AreEqual(1, zone.GetAllNodes().Count());
            Assert.AreSame(zone.GetRootNode(), zone.GetNodeFromID(zone.GetRootNode().GetNodeID()));
        }

        [Test]
        public void CreateRootNodeIfMissing_CalledTwice_DoesNotDuplicate()
        {
            zone.CreateRootNodeIfMissing();
            zone.CreateRootNodeIfMissing();

            Assert.AreEqual(1, zone.GetAllNodes().Count());
        }

        [Test]
        public void CreateChildNode_AddsRelationAndOffsetsPosition()
        {
            zone.CreateRootNodeIfMissing();
            ZoneNode root = zone.GetRootNode();

            zone.CreateChildNode(root);
            ZoneNode child = zone.GetAllNodes().Last();

            Assert.IsTrue(Zone.IsRelated(root, child));
            Assert.AreEqual(new Vector2(480f, 30f), child.GetPosition());
        }

        [Test]
        public void IsRelated_UnrelatedNodes_ReturnsFalse()
        {
            zone.CreateRootNodeIfMissing();
            ZoneNode root = zone.GetRootNode();
            var unrelated = tracker.Create<ZoneNode>("unrelated");
            unrelated.preventLocalizationForTests = true;

            Assert.IsFalse(Zone.IsRelated(root, unrelated));
        }

        [Test]
        public void ToggleRelation_AddsThenRemovesRelation()
        {
            var parent = tracker.Create<ZoneNode>("parent");
            parent.preventLocalizationForTests = true;
            var child = tracker.Create<ZoneNode>("child");
            child.preventLocalizationForTests = true;

            zone.ToggleRelation(parent, child);
            Assert.IsTrue(Zone.IsRelated(parent, child));

            zone.ToggleRelation(parent, child);
            Assert.IsFalse(Zone.IsRelated(parent, child));
        }

        [Test]
        public void DeleteNode_RemovesFromListAndCleansDanglingChildren()
        {
            zone.CreateRootNodeIfMissing();
            ZoneNode root = zone.GetRootNode();
            zone.CreateChildNode(root);
            ZoneNode child = zone.GetAllNodes().Last();

            LogAssert.ignoreFailingMessages = true;
            zone.DeleteNode(child);
            LogAssert.ignoreFailingMessages = false;

            Assert.AreEqual(1, zone.GetAllNodes().Count());
            Assert.IsNull(root.GetChildren());
        }

        [Test]
        public void UpdateNodeID_PropagatesIntoChildrenLists()
        {
            zone.CreateRootNodeIfMissing();
            ZoneNode root = zone.GetRootNode();
            zone.CreateChildNode(root);
            ZoneNode child = zone.GetAllNodes().Last();
            string oldID = child.GetNodeID();

            zone.UpdateNodeID(oldID, "manual-new-id");

            CollectionAssert.Contains(root.GetChildren(), "manual-new-id");
            CollectionAssert.DoesNotContain(root.GetChildren(), oldID);
        }

        [Test]
        public void UpdateNodeID_PropagatesIntoGroups()
        {
            ZoneNodeGroup group = zone.CreateZoneNodeGroup(Vector2.zero);
            group.AddNodeID("old-id");

            zone.UpdateNodeID("old-id", "new-id");

            Assert.IsTrue(group.ContainsNodeID("new-id"));
            Assert.IsFalse(group.ContainsNodeID("old-id"));
        }

        [Test]
        public void CreateZoneNodeGroup_UsesDefaultDimensions()
        {
            ZoneNodeGroup group = zone.CreateZoneNodeGroup(new Vector2(10f, 20f));

            Assert.AreEqual(new Rect(10f, 20f, 250f, 100f), group.GetRect());
        }

        [Test]
        public void DeleteGroup_RemovesFromAllGroups()
        {
            ZoneNodeGroup group = zone.CreateZoneNodeGroup(Vector2.zero);
            zone.DeleteGroup(group);

            Assert.IsFalse(zone.GetAllGroups().Contains(group));
        }

        [Test]
        public void SetGroupRect_UpdatesRect()
        {
            ZoneNodeGroup group = zone.CreateZoneNodeGroup(Vector2.zero);
            var newRect = new Rect(5f, 6f, 7f, 8f);

            zone.SetGroupRect(group, newRect);

            Assert.AreEqual(newRect, group.GetRect());
        }

        [Test]
        public void GetLocalizationEntries_IncludesEachNodesEntries()
        {
            zone.CreateRootNodeIfMissing();
            ZoneNode root = zone.GetRootNode();
            zone.CreateChildNode(root);

            // One entry for the Zone's own display name, plus one per node (root + child)
            Assert.AreEqual(3, zone.GetLocalizationEntries().Count);
        }
        #endregion
    }
}
