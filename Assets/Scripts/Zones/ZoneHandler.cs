using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using LowDefMustard.Control;
using LowDefMustard.Zones;
using LowDefMustard.Utils;
using LowDefMustard.Localization;
using Frankie.Core;
using Frankie.Control;
using Frankie.Utils.Localization;

namespace Frankie.Zones
{
    [ExecuteInEditMode]
    public class ZoneHandler : ZoneHandlerBase, IRaycastable, ILocalizable
    {
        // Localization Properties
        public LocalizationTableType localizationTableType { get; } = LocalizationTableType.Zones;
        
        // Tunables 
        [Header("Zone Handler-Implemented Parameters")]
        [SerializeField] private bool overrideDefaultInteractionDistance = false;
        [SerializeField] private float interactionDistance = 0.3f;
        [SerializeField] private float delayToDestroyAfterSceneLoading = 0.1f;
        [Header("Game Object (Dis)Enablement")]
        [SerializeField] [Tooltip("If left null, will attempt to auto-populate from parent")] private Room roomParent;
        [SerializeField] private bool disableOnExit = true;
        [Header("Warp Properties")]
        [SerializeField] private bool randomizeChoice = true;
        [SerializeField][SimpleLocalizedString(LocalizationTableType.Zones, true)] private LocalizedString localizedChoiceMessage;

        // State
        private bool inTransitToNextScene = false;
        private string queuedZoneNodeID;
        private PlayerStateMachine cachedPlayerStateMachine;
        private PlayerController cachedPlayerController;

        // Cached References
        private Fader fader;

        // Events
        public UnityEvent zoneInteraction;

        #region UnityMethods
        private void OnDestroy()
        {
            ILocalizable.TriggerOnDestroy(this);
        }
        #endregion

        #region PublicMethods
        private void ToggleRoomParent(bool enable)
        {
            if (roomParent == null)
            {
                Transform parentTransform = gameObject.transform.parent;
                if (parentTransform != null) { parentTransform.TryGetComponent(out roomParent); }
            }
            if (roomParent != null) { roomParent.ToggleRoom(enable, true); }
        }

        public void AttemptToWarpPlayer(PlayerStateMachine passPlayerStateMachine) // Callable by Unity Events
        {
            if (!passPlayerStateMachine.TryGetComponent(out PlayerController passPlayerController)) { return; }
            AttemptToWarpPlayer(passPlayerStateMachine, passPlayerController);
        }

        public static ZoneHandler FindZoneHandler(string zoneNodeID)
        {
            if (string.IsNullOrEmpty(zoneNodeID)) { return null; }
            foreach (ZoneHandler zoneHandler in FindObjectsByType<ZoneHandler>(FindObjectsInactive.Include))
            {
                ZoneNode candidateZoneNode = zoneHandler.GetZoneNode();
                if (candidateZoneNode != null && candidateZoneNode.GetNodeID() == zoneNodeID) { return zoneHandler; }
            }
            return null;
        }

        public void ReceiveExternallyWarpedPlayer(PlayerController playerController)
        {
            if (playerController == null) { return; }
            PlacePlayer(playerController);
            ToggleRoomParent(true);
        }
        #endregion

        #region WarpMethods
        private void SetUpPlayerReferences(PlayerStateMachine setPlayerStateMachine, PlayerController setPlayerController)
        {
            cachedPlayerStateMachine = setPlayerStateMachine;
            cachedPlayerController = setPlayerController;
        }

        private void SetupPlayerReferences()
        {
            GameObject playerObject = Player.FindPlayerObject();
            if (playerObject == null) { return; }
            cachedPlayerStateMachine = playerObject.GetComponent<PlayerStateMachine>();
            cachedPlayerController = playerObject.GetComponent<PlayerController>();
        }

        private bool? IsSimpleWarp(PlayerStateMachine passPlayerStateMachine)
        {
            if (zoneNode == null || zoneNode.GetChildren() == null) { return null; }
            return GetFilteredZoneNodes(passPlayerStateMachine).Count == 1 || randomizeChoice;
        }

        private void AttemptToWarpPlayer(PlayerStateMachine setPlayerStateMachine, PlayerController setPlayerController)
        {
            if (setPlayerStateMachine == null || setPlayerController == null) { return; }
            SetUpPlayerReferences(setPlayerStateMachine, setPlayerController);
            if (TryStartViableSceneTransition(zoneNode)) { return; } // scene transition (started or refused) replaces any local warp

            bool? isSimpleWarp = IsSimpleWarp(setPlayerStateMachine);
            switch (isSimpleWarp)
            {
                case null:
                    return;
                case true:
                {
                    string nextNodeID = SelectRandomChildNodeID(cachedPlayerStateMachine);
                    WarpPlayerToSpecificNode(nextNodeID);
                    break;
                }
                case false:
                {
                    setPlayerStateMachine.EnterDialogue(localizedChoiceMessage.GetSafeLocalizedString(), GetZoneNameZoneNodePairs(setPlayerStateMachine));
                    break;
                }
            }
        }

        private List<ChoiceActionPair> GetZoneNameZoneNodePairs(PlayerStateMachine playerStateMachine)
        {
            var choiceActionPairs = new List<ChoiceActionPair>();
            foreach ((string childNodeID, ZoneNode childNode) in GetFilteredZoneNodes(playerStateMachine))
            {
                if (childNodeID == null || string.IsNullOrEmpty(childNodeID) || childNode == null) { continue; }
                var choiceActionPair = new ChoiceActionPair(childNode.GetDisplayName(), () => WarpPlayerToSpecificNode(childNodeID));
                choiceActionPairs.Add(choiceActionPair);
            }
            return choiceActionPairs;
        }

        private void WarpPlayerToSpecificNode(string nodeID)
        {
            ZoneNode nextNode = Zone.GetFromName(zoneNode.GetZoneName()).GetNodeFromID(nodeID);
            if (nextNode == null) { return; }

            if (TryStartViableSceneTransition(nextNode)) { return; } // Scene warp happens via fader in QueuedMoveToNextNode
            ExecuteWarpToNode(nextNode.GetNodeID());
        }

        private string SelectRandomChildNodeID(PlayerStateMachine passPlayerStateMachine)
        {
            List<(string, ZoneNode)> childNodeOptions = GetFilteredZoneNodes(passPlayerStateMachine);
            if (zoneNode == null || childNodeOptions.Count == 0) { return null; }

            int nodeIndex = UnityEngine.Random.Range(0, childNodeOptions.Count);
            var (childNodeID, _) = childNodeOptions[nodeIndex];
            return childNodeID;
        }
        #endregion

        #region NodeTraversalMethods
        private void ExecuteWarpToNode(string nextNodeID)
        {
            if (cachedPlayerController == null) { SetupPlayerReferences(); }
            if (cachedPlayerController == null) { return; }
            
            ZoneHandler nextZoneHandler = FindZoneHandler(nextNodeID);
            if (nextZoneHandler != null)
            {
                nextZoneHandler.PlacePlayer(cachedPlayerController);
                SwapActiveRoomParents(nextZoneHandler);
                zoneInteraction?.Invoke();
                queuedZoneNodeID = null;
            }

            // Failsafe -- no movement
            ExitMove();
        }

        private void PlacePlayer(PlayerController playerController)
        {
            if (playerController == null) { return; }
            
            Vector3 warpPosition = GetWarpPosition();
            playerController.gameObject.transform.position = warpPosition;
            if (HasWarpPosition())
            {
                Vector2 lookDirection = warpPosition - transform.position;
                lookDirection.Normalize();
                playerController.GetPlayerMover().SetLookDirection(lookDirection);
            }
            playerController.GetPlayerMover().ResetHistory(warpPosition);
        }

        private void ExitMove()
        {
            if (cachedPlayerStateMachine == null) { SetupPlayerReferences(); }
            if (cachedPlayerController == null) { return; }
            
            cachedPlayerStateMachine.SetZoneTransitionStatus(true);
            cachedPlayerStateMachine.EnterWorld();
            if (inTransitToNextScene) { RemoveZoneHandler(); }
            SetUpPlayerReferences(null, null);
        }

        private void SwapActiveRoomParents(ZoneHandler nextZoneHandler)
        {
            DisableCurrentRoomParent();
            nextZoneHandler.ToggleRoomParent(true);
        }

        private void DisableCurrentRoomParent()
        {
            if (disableOnExit) { ToggleRoomParent(false); }
        }
        #endregion

        #region SceneTransitionMethods
        private bool TryStartViableSceneTransition(ZoneNode startZoneNode)
        {
            if (startZoneNode == null || !startZoneNode.HasLinkedSceneReference()) { return false; }

            ZoneNode linkedZoneNode = startZoneNode.GetLinkedZoneNode();
            Zone linkedZone = linkedZoneNode.GetZone();
            
            if (cachedPlayerStateMachine == null) { SetupPlayerReferences(); }
            if (cachedPlayerStateMachine != null && TransitionToNextScene(linkedZone, linkedZoneNode)) // NOTE:  Exit inTransition done on queued move
            {
                cachedPlayerStateMachine.EnterZoneTransition();
            }
            else { SetUpPlayerReferences(null, null); } // Refused ~ player stays, refs reset (same as ExitMove)
            return true;
        }

        private void QueuedMoveToNextNode()
        {
            if (queuedZoneNodeID == null) { ExitMove(); return; } // The next scene didn't load (HandleSceneLoadFailed) ~ hand back control;  still in transit, so ExitMove removes the stale handler
            ExecuteWarpToNode(queuedZoneNodeID);
        }

        private bool TransitionToNextScene(Zone nextZone, ZoneNode nextNode)
        {
            var faderEventTriggers = new FaderEventTriggers<TransitionType>(null, HandleFadingPeak, QueuedMoveToNextNode, null, HandleSceneLoadFailed);
            if (!Fader.FadeToZone(nextZone, faderEventTriggers, true)) { return false; }

            queuedZoneNodeID = nextNode.GetNodeID(); // Set after the fade starts ~ a refused transition leaves no stale queue (callbacks fire at the peak / fade out)
            return true;
        }

        private void RemoveZoneHandler()
        {
            Destroy(gameObject, delayToDestroyAfterSceneLoading);
        }

        private void HandleFadingPeak()
        {
            DisableCurrentRoomParent(); // Required for save state
            SetZoneHandlerToPersistOnSceneTransition(); // Call after Disable to avoid room popping off of parent
        }
        
        private void SetZoneHandlerToPersistOnSceneTransition()
        {
            inTransitToNextScene = true;
            gameObject.transform.parent = null;
            DontDestroyOnLoad(gameObject);
        }

        private void HandleSceneLoadFailed()
        {
            // N.B. Minimal recovery here ~ only accessible via broken scene setup (will hand back control, but scene itself will be altered via onPeak actions)
            //  -> Could do more to attempt to recover the scene, but practically the setup should be fixed instead
            
            queuedZoneNodeID = null; 
        }
        #endregion

        #region NodeFilteringMethods
        private List<(string, ZoneNode)> GetFilteredZoneNodes(PlayerStateMachine passPlayerStateMachine)
        {
            var filteredZoneNodes = new List<(string, ZoneNode)>();
            Zone zone = Zone.GetFromName(zoneNode.GetZoneName());
            if (zone == null) { return filteredZoneNodes; }

            foreach (string candidateNodeID in zoneNode.GetChildren())
            {
                if (!IsZoneNodeAvailable(passPlayerStateMachine, zone, candidateNodeID, out ZoneNode candidateNode)) { continue; }
                filteredZoneNodes.Add((candidateNodeID, candidateNode));
            }
            return filteredZoneNodes;
        }

        private bool IsZoneNodeAvailable(PlayerStateMachine passPlayerStateMachine, Zone zone, string zoneNodeID, out ZoneNode candidateNode)
        {
            candidateNode = zone.GetNodeFromID(zoneNodeID);
            return candidateNode != null && candidateNode.CheckCondition(GetEvaluators(passPlayerStateMachine));
        }

        private IEnumerable<IPredicateEvaluator> GetEvaluators(PlayerStateMachine passPlayerStateMachine)
        {
            return passPlayerStateMachine.GetComponentsInChildren<IPredicateEvaluator>();
        }
        #endregion

        #region Interfaces
        public CursorType GetCursorType() => CursorType.Zone;

        public bool HandleRaycast(PlayerStateMachine playerStateMachine, PlayerController playerController, ControllerInputType inputType, ControllerInputType matchType)
        {
            if (!IRaycastable.CheckDistance(gameObject, transform.position, playerController, overrideDefaultInteractionDistance, interactionDistance))
            {
                return false;
            }

            if (inputType == matchType)
            {
                AttemptToWarpPlayer(playerStateMachine, playerController);
            }
            return true;
        }
        
        public List<TableEntryReference> GetLocalizationEntries()
        {
            return new List<TableEntryReference>
            {
                localizedChoiceMessage.TableEntryReference
            };
        }
        #endregion
    }
}
