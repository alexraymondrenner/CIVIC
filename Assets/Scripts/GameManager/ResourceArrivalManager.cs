using System;
using System.Collections;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.UI;

[Serializable]
public class InjuctVideoSetting
{
    public ElementType type;
    public VideoClip videoClip;
}

// Master-only scheduled travel. Arrival is driven by the simulation clock.
public class ResourceArrivalState
{
    public string resourceId;
    public string injuctId; // Null when traveling somewhere without an injuct.
    public double arrivalTime;
}

// Master-only knowledge about which resources are currently AT an injuct.
public class InjuctArrivalState
{
    public readonly HashSet<string> arrivedResources = new HashSet<string>();
}

// Replicated by resource-arrived / resource-left events; Master validates resolutions.
public class InjuctResolveState
{
    public string resourceId;
    public int resolverActorNumber;
}

public class ResourceArrivalManager : MonoBehaviour, IOnEventCallback
{
    // Keep existing event codes compatible with the rest of the project.
    private const byte RESOURCE_EN_ROUTE_EVENT = 10; // Legacy, may be raised elsewhere.
    private const byte RESOURCE_CANCELLED_EVENT = 11; // Legacy, may be raised elsewhere.
    private const byte RESOURCE_ARRIVED_EVENT = 12;
    private const byte INJUCT_RESOLVE_REQUEST_EVENT = 13;
    private const byte INJUCT_RESOLVED_EVENT = 14;
    private const byte TRAVEL_REQUEST_EVENT = 15;
    private const byte TRAVEL_STARTED_EVENT = 16;
    private const byte TRAVEL_FINISHED_EVENT = 17;
    private const byte RESOURCE_REMOVED_EVENT = 19;
    private const byte IMMEDIATE_ARRIVAL_EVENT = 20;
    private const byte RESOURCE_LEFT_INJUCT_EVENT = 21;
    private const byte TRAVEL_REJECTED_EVENT = 22;

    [Header("Travel settings: map units per full normalized axis")]
    [SerializeField] private float xMapUnits = 100f;
    [SerializeField] private float yMapUnits = 100f;
    [SerializeField] private float resourceSpeedUnitsPerSecond = 10f;

    [Header("Inject Reveal Videos")]
    [SerializeField] private List<InjuctVideoSetting> injuctVideos = new List<InjuctVideoSetting>();

    private SimulationTimeManager simulationTimeManager;
    private GameManager gameManager;
    private TimedEventManager timedEventManager;

    // Master state.
    private readonly Dictionary<string, ResourceArrivalState> pendingArrivals = new Dictionary<string, ResourceArrivalState>();
    private readonly Dictionary<string, string> nearbyInjuctByResource = new Dictionary<string, string>();
    private readonly Dictionary<string, InjuctArrivalState> arrivalsByInjuct = new Dictionary<string, InjuctArrivalState>();

    // Mirrored to clients by Photon events.
    private readonly HashSet<string> resourcesEnRoute = new HashSet<string>();
    private readonly Dictionary<string, InjuctResolveState> resolutionByInjuct = new Dictionary<string, InjuctResolveState>();

    // Local interaction state: no independent coroutines that may unlock too early.
    private readonly HashSet<string> awaitingTravelStart = new HashSet<string>();
    private readonly Dictionary<string, double> resourceUnlockTimes = new Dictionary<string, double>();

    // Avoid duplicate immediate arrivals from simultaneous publish requests.
    private readonly HashSet<string> immediateArrivalsInProgress = new HashSet<string>();

    private void Awake()
    {
        simulationTimeManager = GetComponent<SimulationTimeManager>();
        gameManager = GetComponent<GameManager>();
        timedEventManager = GetComponent<TimedEventManager>();
        if (simulationTimeManager == null) Debug.LogError("Missing SimulationTimeManager.");
        if (gameManager == null) Debug.LogError("Missing GameManager.");
        if (timedEventManager == null) Debug.LogWarning("Missing TimedEventManager; reveal videos disabled.");
    }

    private void OnEnable() { PhotonNetwork.AddCallbackTarget(this); }
    private void OnDisable() { PhotonNetwork.RemoveCallbackTarget(this); }

    private void Update()
    {
        UpdateCooldowns();

        if (!PhotonNetwork.IsMasterClient || simulationTimeManager == null ||
            !simulationTimeManager.HasStarted || !simulationTimeManager.IsRunning)
            return;

        CheckPendingArrivals();
    }

    // =========================== TRAVEL ===========================

    // Existing GameManager / DragAndDrop API.
    public void RequestResourceTravel(string resourceId, Vector2 from, Vector2 to)
    {
        if (!PhotonNetwork.InRoom || string.IsNullOrEmpty(resourceId) ||
            (to - from).sqrMagnitude < 0.00000001f ||
            resourcesEnRoute.Contains(resourceId) || awaitingTravelStart.Contains(resourceId))
            return;

        awaitingTravelStart.Add(resourceId);
        RefreshResourceDragging(resourceId);
        object[] content = { resourceId, from.x, from.y, to.x, to.y };
        PhotonNetwork.RaiseEvent(TRAVEL_REQUEST_EVENT, content,
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
    }

    public bool IsResourceEnRoute(string resourceId)
    {
        return resourcesEnRoute.Contains(resourceId) || awaitingTravelStart.Contains(resourceId);
    }

    // Master-only: read the active trip and its remaining simulation time.
    public bool TryGetTravelInfo(string resourceId, out string injuctId,
        out double remainingSimulationSeconds)
    {
        injuctId = null;
        remainingSimulationSeconds = 0;
        ResourceArrivalState trip;
        if (!PhotonNetwork.IsMasterClient || simulationTimeManager == null ||
            !pendingArrivals.TryGetValue(resourceId, out trip)) return false;
        injuctId = trip.injuctId;
        remainingSimulationSeconds = Math.Max(0,
            trip.arrivalTime - simulationTimeManager.ElapsedTime);
        return true;
    }

    // Master-only: actual arrival, not merely a proximity/travel association.
    public bool HasResourceArrivedAtInjuct(string injuctId, string resourceId)
    {
        InjuctArrivalState state;
        return PhotonNetwork.IsMasterClient &&
            arrivalsByInjuct.TryGetValue(injuctId, out state) &&
            state.arrivedResources.Contains(resourceId);
    }

    private void HandleTravelRequest(object customData, int sender)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        object[] data = customData as object[];
        if (data == null || data.Length < 5) return;
        string resourceId = data[0] as string;
        if (string.IsNullOrEmpty(resourceId)) return;

        GameObject obj = FindElementObject(resourceId);
        ElementData resource = UserDataManager.Instance.GetData(resourceId);
        PhotonView view = obj != null ? obj.GetComponent<PhotonView>() : null;
        if (obj == null || resource == null || resource.GetString("Element Category") != "Resource" ||
            (view != null && view.OwnerActorNr != sender) ||
            pendingArrivals.ContainsKey(resourceId) || resourcesEnRoute.Contains(resourceId))
        {
            RejectTravel(resourceId, sender);
            return;
        }

        Vector2 from = new Vector2(Convert.ToSingle(data[1]), Convert.ToSingle(data[2]));
        Vector2 to = new Vector2(Convert.ToSingle(data[3]), Convert.ToSingle(data[4]));
        float travelUnits = Mathf.Abs(to.x - from.x) * xMapUnits +
                            Mathf.Abs(to.y - from.y) * yMapUnits;
        if (travelUnits < 0.0001f || simulationTimeManager == null)
        {
            RejectTravel(resourceId, sender);
            return;
        }

        float duration = travelUnits / Mathf.Max(0.001f, resourceSpeedUnitsPerSecond);
        string injuctId;
        nearbyInjuctByResource.TryGetValue(resourceId, out injuctId);
        nearbyInjuctByResource.Remove(resourceId);

        pendingArrivals[resourceId] = new ResourceArrivalState
        {
            resourceId = resourceId,
            injuctId = injuctId,
            arrivalTime = simulationTimeManager.ElapsedTime + duration
        };
        resourcesEnRoute.Add(resourceId);

        PhotonNetwork.RaiseEvent(TRAVEL_STARTED_EVENT,
            new object[] { resourceId, duration, resource.type.ToString() },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
    }

    private void RejectTravel(string resourceId, int sender)
    {
        PhotonNetwork.RaiseEvent(TRAVEL_REJECTED_EVENT, new object[] { resourceId },
            new RaiseEventOptions { TargetActors = new int[] { sender } }, SendOptions.SendReliable);
    }

    private void HandleTravelStarted(object customData)
    {
        object[] data = customData as object[];
        if (data == null || data.Length < 3) return;
        string resourceId = data[0] as string;
        if (string.IsNullOrEmpty(resourceId)) return;
        float duration = Convert.ToSingle(data[1]);
        string type = data[2] as string;
        awaitingTravelStart.Remove(resourceId);
        resourcesEnRoute.Add(resourceId);
        RefreshResourceDragging(resourceId);
        ShowSystemUpdate($"{type} en route. ETA: {duration:F1} s", type);
    }

    private void HandleTravelFinished(object customData)
    {
        object[] data = customData as object[];
        if (data == null || data.Length < 1) return;
        string resourceId = data[0] as string;
        if (string.IsNullOrEmpty(resourceId)) return;
        awaitingTravelStart.Remove(resourceId);
        resourcesEnRoute.Remove(resourceId);
        RefreshResourceDragging(resourceId);
        ElementData resource = UserDataManager.Instance.GetData(resourceId);
        if (resource != null)
            ShowSystemUpdate($"{resource.type} has arrived at its destination.", resource.type.ToString());
    }

    // GameManager's existing proximity callback. waitTime is intentionally kept
    // for compatibility, but travel time is calculated from distance now.
    public void StartArrival(string injuctId, string resourceId, float waitTime)
    {
        if (!PhotonNetwork.IsMasterClient || string.IsNullOrEmpty(injuctId) ||
            string.IsNullOrEmpty(resourceId)) return;
        if (UserDataManager.Instance.GetData(injuctId) == null ||
            UserDataManager.Instance.GetData(resourceId) == null) return;

        ResourceArrivalState trip;
        if (pendingArrivals.TryGetValue(resourceId, out trip))
            trip.injuctId = injuctId;
        else
            nearbyInjuctByResource[resourceId] = injuctId;
    }

    // Called by GameManager whenever resource stops being near this injuct.
    // IMPORTANT: also handles departures AFTER a completed arrival.
    public void CancelArrival(string injuctId, string resourceId)
    {
        if (!PhotonNetwork.IsMasterClient || string.IsNullOrEmpty(injuctId) ||
            string.IsNullOrEmpty(resourceId)) return;

        string nearby;
        if (nearbyInjuctByResource.TryGetValue(resourceId, out nearby) && nearby == injuctId)
            nearbyInjuctByResource.Remove(resourceId);

        ResourceArrivalState trip;
        if (pendingArrivals.TryGetValue(resourceId, out trip) && trip.injuctId == injuctId)
            trip.injuctId = null; // Resource still travels; just no injuct arrival.

        InjuctArrivalState arrived;
        if (!arrivalsByInjuct.TryGetValue(injuctId, out arrived) ||
            !arrived.arrivedResources.Remove(resourceId))
            return;

        // Correct resource must still be present to resolve the injuct.
        // If another correct resource remains, give it permission instead.
        InjuctResolveState replacement = FindEligibleResolver(injuctId, arrived);
        if (replacement == null)
            resolutionByInjuct.Remove(injuctId);
        else
            resolutionByInjuct[injuctId] = replacement;

        PhotonNetwork.RaiseEvent(RESOURCE_LEFT_INJUCT_EVENT,
            new object[] { injuctId, resourceId,
                replacement != null ? replacement.resourceId : "",
                replacement != null ? replacement.resolverActorNumber : -1 },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
    }

    private void CheckPendingArrivals()
    {
        if (pendingArrivals.Count == 0) return;
        List<string> finished = new List<string>();
        List<string> invalid = new List<string>();
        double now = simulationTimeManager.ElapsedTime;

        foreach (KeyValuePair<string, ResourceArrivalState> pair in pendingArrivals)
        {
            ResourceArrivalState trip = pair.Value;
            if (trip == null || UserDataManager.Instance.GetData(trip.resourceId) == null)
                invalid.Add(pair.Key);
            else if (now >= trip.arrivalTime)
                finished.Add(pair.Key);
        }

        foreach (string id in invalid)
            EndTravel(id);

        foreach (string id in finished)
        {
            ResourceArrivalState trip;
            if (!pendingArrivals.TryGetValue(id, out trip)) continue;
            CompleteArrival(trip);
            EndTravel(id);
        }
    }

    private void EndTravel(string resourceId)
    {
        pendingArrivals.Remove(resourceId);
        resourcesEnRoute.Remove(resourceId);
        PhotonNetwork.RaiseEvent(TRAVEL_FINISHED_EVENT, new object[] { resourceId },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
    }

    // =========================== ARRIVAL ===========================

    private InjuctArrivalState GetOrCreateArrivals(string injuctId)
    {
        InjuctArrivalState state;
        if (!arrivalsByInjuct.TryGetValue(injuctId, out state))
        {
            state = new InjuctArrivalState();
            arrivalsByInjuct.Add(injuctId, state);
        }
        return state;
    }

    // Called ONLY on the Master.
    private void CompleteArrival(ResourceArrivalState trip)
    {
        if (trip == null || string.IsNullOrEmpty(trip.injuctId)) return;
        ElementData injuct = UserDataManager.Instance.GetData(trip.injuctId);
        ElementData resource = UserDataManager.Instance.GetData(trip.resourceId);
        if (injuct == null || resource == null) return;

        InjuctArrivalState state = GetOrCreateArrivals(trip.injuctId);
        if (!state.arrivedResources.Add(trip.resourceId)) return; // Already physically there.

        bool correct = IsCorrectResource(injuct, resource);
        int owner = correct ? GetResourceOwnerActorNumber(trip.resourceId) : -1;
        if (correct && owner > 0)
        {
            UserDataManager.Instance.SetValue(trip.injuctId, "Can be resolved", "Yes");
            ShowSystemUpdate("The arrived resource is the correct resource.", injuct.type.ToString());


            resolutionByInjuct[trip.injuctId] = new InjuctResolveState
            {
                resourceId = trip.resourceId,
                resolverActorNumber = owner
            };
        }
        else
            ShowSystemUpdate("The arrived resource is not the correct resource.", injuct.type.ToString());



        Debug.Log($"ARRIVAL: {trip.resourceId} -> {trip.injuctId}, correct={correct}");
        PhotonNetwork.RaiseEvent(RESOURCE_ARRIVED_EVENT,
            new object[] { trip.injuctId, trip.resourceId, correct, owner },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
    }

    private bool IsCorrectResource(ElementData injuct, ElementData resource)
    {
        if (injuct == null || resource == null) return false;
        string correct = injuct.GetString("Correct Resource");
        return !string.IsNullOrWhiteSpace(correct) &&
               resource.type.ToString().Contains(correct);
    }

    private InjuctResolveState FindEligibleResolver(string injuctId, InjuctArrivalState arrived)
    {
        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        if (injuct == null) return null;
        foreach (string resourceId in arrived.arrivedResources)
        {
            ElementData resource = UserDataManager.Instance.GetData(resourceId);
            if (!IsCorrectResource(injuct, resource)) continue;
            int actor = GetResourceOwnerActorNumber(resourceId);
            if (actor > 0)
                return new InjuctResolveState { resourceId = resourceId, resolverActorNumber = actor };
        }
        return null;
    }

    private int GetResourceOwnerActorNumber(string resourceId)
    {
        GameObject obj = FindElementObject(resourceId);
        PhotonView view = obj != null ? obj.GetComponent<PhotonView>() : null;
        return view != null && view.Owner != null ? view.OwnerActorNr : -1;
    }

    private void HandleResourceArrivedEvent(object customData)
    {
        object[] data = customData as object[];
        if (data == null || data.Length < 4) return;
        string injuctId = data[0] as string;
        string resourceId = data[1] as string;
        if (string.IsNullOrEmpty(injuctId) || string.IsNullOrEmpty(resourceId)) return;
        bool correct = (bool)data[2];
        int actor = Convert.ToInt32(data[3]);
        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        ElementData resource = UserDataManager.Instance.GetData(resourceId);
        GameObject obj = FindElementObject(injuctId);
        if (injuct == null || resource == null) return;

        if (correct && actor > 0)
            resolutionByInjuct[injuctId] =
                new InjuctResolveState { resourceId = resourceId, resolverActorNumber = actor };

        // A reveal is one-way. Only unrevealed injucts may become Pending.
        string revealState = injuct.GetString("Revealed");
        if (revealState != "Yes" && revealState != "Ready")
        {
            UserDataManager.Instance.SetValue(injuctId, "Revealed", "Ready");
            obj.GetComponent<Image>().color = Color.green;
        }

        ShowSystemUpdate(resource.type + " has arrived!", injuct.type.ToString());

    }

    private void HandleResourceLeftInjuctEvent(object customData)
    {
        object[] data = customData as object[];
        if (data == null || data.Length < 4) return;
        string injuctId = data[0] as string;
        string departingResourceId = data[1] as string;
        string replacementResourceId = data[2] as string;
        int actor = Convert.ToInt32(data[3]);
        if (string.IsNullOrEmpty(injuctId)) return;

        if (actor > 0 && !string.IsNullOrEmpty(replacementResourceId))
            resolutionByInjuct[injuctId] = new InjuctResolveState
            {
                resourceId = replacementResourceId,
                resolverActorNumber = actor
            };
        else
            resolutionByInjuct.Remove(injuctId);

        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        if (injuct != null)
            UserDataManager.Instance.SetValue(injuctId, "Can be resolved", actor > 0 ? "Yes" : "No");

        // NEVER change "Revealed" here: leaving must not queue another video.
        Debug.Log($"DEPARTURE: {departingResourceId} left {injuctId}");
    }

    // Existing public method; video can be extracted without touching arrival logic.
    public void RevealInject(string injuctId)
    {
        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        if (injuct == null || injuct.GetString("Revealed") != "Ready") return;

        UserDataManager.Instance.SetValue(injuctId, "Revealed", "Yes");
        ShowSystemUpdate("The inject has been revealed", injuct.type.ToString());
        GameObject obj = FindElementObject(injuctId);
        if (obj != null && gameManager != null)
            gameManager.ApplyElementIcon(obj, injuct.type);

        VideoClip video = GetInjuctVideo(injuct.type);
        if (video != null && timedEventManager != null)
        {
            timedEventManager.ShowFullScreenVideo(video);

            obj.GetComponent<Image>().color = Color.white;
        }
    }

    // =========================== RESOLUTION ===========================

    public bool CanLocalPlayerResolve(string injuctId)
    {
        if (PhotonNetwork.LocalPlayer == null || string.IsNullOrEmpty(injuctId)) return false;
        InjuctResolveState resolution;
        return resolutionByInjuct.TryGetValue(injuctId, out resolution) &&
               resolution.resolverActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
    }

    // Keep original public signature so existing UI callbacks still compile.
    public void RequestResolveInjuct(string injuctId)
    {
        if (!PhotonNetwork.InRoom || string.IsNullOrEmpty(injuctId)) return;
        PhotonNetwork.RaiseEvent(INJUCT_RESOLVE_REQUEST_EVENT,
            new object[] { injuctId },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
    }

    private void HandleResolveRequest(object customData, int sender)
    {
        if (!PhotonNetwork.IsMasterClient || simulationTimeManager == null) return;
        object[] data = customData as object[];
        if (data == null || data.Length < 1) return;
        string injuctId = data[0] as string;
        if (string.IsNullOrEmpty(injuctId)) return;

        InjuctResolveState resolution;
        if (!resolutionByInjuct.TryGetValue(injuctId, out resolution) ||
            sender != resolution.resolverActorNumber) return;
        InjuctArrivalState arrived;
        if (!arrivalsByInjuct.TryGetValue(injuctId, out arrived) ||
            !arrived.arrivedResources.Contains(resolution.resourceId)) return;
        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        if (injuct == null ||injuct.GetString("Revealed") != "Yes" ||injuct.GetString("Can be resolved") != "Yes")
        {
            return;
        }

        float.TryParse(injuct.GetString("TimeResolve"), out float lockTime);

        double unlockTime = simulationTimeManager.ElapsedTime + lockTime;
        string resourceId = resolution.resourceId;
        resolutionByInjuct.Remove(injuctId);
        ClearArrivalStateForInjuct(injuctId);

        PhotonNetwork.RaiseEvent(INJUCT_RESOLVED_EVENT,
            new object[] { injuctId, resourceId, unlockTime },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
    }

    private void HandleInjuctResolvedEvent(object customData)
    {
        object[] data = customData as object[];
        if (data == null || data.Length < 3) return;
        string injuctId = data[0] as string;
        string resourceId = data[1] as string;
        double unlockTime = Convert.ToDouble(data[2]);
        if (string.IsNullOrEmpty(injuctId)) return;

        resolutionByInjuct.Remove(injuctId);
        if (!string.IsNullOrEmpty(resourceId))
        {
            double oldTime;
            resourceUnlockTimes.TryGetValue(resourceId, out oldTime);
            resourceUnlockTimes[resourceId] = Math.Max(oldTime, unlockTime);
            RefreshResourceDragging(resourceId);
        }

        ElementData injuct = UserDataManager.Instance.GetData(injuctId);
        if (injuct != null)
        {
            UserDataManager.Instance.SetValue(injuctId, "Can be resolved", "No");
            ShowSystemUpdate(injuct.type + " has been resolved.", injuct.type.ToString());
        }
        GameObject obj = FindElementObject(injuctId);
        if (obj != null) Destroy(obj);
    }

    private void ClearArrivalStateForInjuct(string injuctId)
    {
        arrivalsByInjuct.Remove(injuctId);
        // Preserve travel: a resource can still reach its destination after
        // the injuct disappears, without raising an injuct arrival event.
        foreach (ResourceArrivalState trip in pendingArrivals.Values)
            if (trip != null && trip.injuctId == injuctId) trip.injuctId = null;

        List<string> clear = new List<string>();
        foreach (KeyValuePair<string, string> pair in nearbyInjuctByResource)
            if (pair.Value == injuctId) clear.Add(pair.Key);
        foreach (string id in clear) nearbyInjuctByResource.Remove(id);
    }

    // =========================== RESOURCE REMOVAL ===========================

    public void CancelRemovedResource(string resourceId)
    {
        if (string.IsNullOrEmpty(resourceId)) return;
        ClearRemovedResourceState(resourceId);
        if (!PhotonNetwork.InRoom) return;
        PhotonNetwork.RaiseEvent(RESOURCE_REMOVED_EVENT, new object[] { resourceId },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    private void ClearRemovedResourceState(string resourceId)
    {
        resourcesEnRoute.Remove(resourceId);
        awaitingTravelStart.Remove(resourceId);
        resourceUnlockTimes.Remove(resourceId);
        RefreshResourceDragging(resourceId);

        if (!PhotonNetwork.IsMasterClient) return;
        pendingArrivals.Remove(resourceId);
        nearbyInjuctByResource.Remove(resourceId);
        List<string> injuctIds = new List<string>(arrivalsByInjuct.Keys);
        foreach (string injuctId in injuctIds)
            CancelArrival(injuctId, resourceId);
    }

    // Publishing at an injuct without a drag/travel animation.
    public void RequestImmediateArrival(string resourceId)
    {
        if (!PhotonNetwork.InRoom || string.IsNullOrEmpty(resourceId)) return;
        PhotonNetwork.RaiseEvent(IMMEDIATE_ARRIVAL_EVENT, new object[] { resourceId },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
    }

    private IEnumerator HandleImmediateArrival(string resourceId)
    {
        if (!PhotonNetwork.IsMasterClient || !immediateArrivalsInProgress.Add(resourceId)) yield break;
        try
        {
            float timeout = Time.realtimeSinceStartup + 2f;
            while (FindElementObject(resourceId) == null && Time.realtimeSinceStartup < timeout)
                yield return null;
            if (FindElementObject(resourceId) == null || gameManager == null) yield break;

            ElementData resource = UserDataManager.Instance.GetData(resourceId);
            if (resource == null || resource.GetString("Element Category") != "Resource") yield break;
            if (resourcesEnRoute.Contains(resourceId) || pendingArrivals.ContainsKey(resourceId)) yield break;

            gameManager.RequestProximityRefresh();
            yield return new WaitForSeconds(0.2f); // Existing publish/proximity ordering workaround.

            string injuctId;
            if (!nearbyInjuctByResource.TryGetValue(resourceId, out injuctId)) yield break;
            nearbyInjuctByResource.Remove(resourceId);
            CompleteArrival(new ResourceArrivalState
            {
                resourceId = resourceId,
                injuctId = injuctId,
                arrivalTime = simulationTimeManager != null ? simulationTimeManager.ElapsedTime : 0
            });
        }
        finally
        {
            immediateArrivalsInProgress.Remove(resourceId);
        }
    }

    // =========================== RESOURCE INTERACTION ===========================

    private void UpdateCooldowns()
    {
        if (simulationTimeManager == null || resourceUnlockTimes.Count == 0) return;
        double now = simulationTimeManager.ElapsedTime;
        List<string> unlocked = new List<string>();
        foreach (KeyValuePair<string, double> pair in resourceUnlockTimes)
            if (now >= pair.Value) unlocked.Add(pair.Key);
        foreach (string id in unlocked)
        {
            resourceUnlockTimes.Remove(id);
            RefreshResourceDragging(id);
        }
    }

    private void RefreshResourceDragging(string resourceId)
    {
        if (string.IsNullOrEmpty(resourceId)) return;
        GameObject obj = FindElementObject(resourceId);
        if (obj == null) return;
        DragAndDrop drag = obj.GetComponent<DragAndDrop>();
        if (drag == null) return;
        bool canDrag = !resourcesEnRoute.Contains(resourceId) &&
                       !awaitingTravelStart.Contains(resourceId) &&
                       !resourceUnlockTimes.ContainsKey(resourceId);
        drag.UpdateDragging(!canDrag);
    }

    // =========================== PHOTON DISPATCH ===========================

    public void OnEvent(EventData photonEvent)
    {
        switch (photonEvent.Code)
        {
            case TRAVEL_REQUEST_EVENT:
                HandleTravelRequest(photonEvent.CustomData, photonEvent.Sender);
                break;
            case TRAVEL_STARTED_EVENT:
                HandleTravelStarted(photonEvent.CustomData);
                break;
            case TRAVEL_FINISHED_EVENT:
                HandleTravelFinished(photonEvent.CustomData);
                break;
            case TRAVEL_REJECTED_EVENT:
                {
                    object[] d = photonEvent.CustomData as object[];
                    if (d != null && d.Length >= 1 && d[0] is string)
                    {
                        string id = (string)d[0];
                        awaitingTravelStart.Remove(id);
                        RefreshResourceDragging(id);
                    }
                    break;
                }
            case RESOURCE_ARRIVED_EVENT:
                HandleResourceArrivedEvent(photonEvent.CustomData);
                break;
            case RESOURCE_LEFT_INJUCT_EVENT:
                HandleResourceLeftInjuctEvent(photonEvent.CustomData);
                break;
            case INJUCT_RESOLVE_REQUEST_EVENT:
                HandleResolveRequest(photonEvent.CustomData, photonEvent.Sender);
                break;
            case INJUCT_RESOLVED_EVENT:
                HandleInjuctResolvedEvent(photonEvent.CustomData);
                break;
            case RESOURCE_REMOVED_EVENT:
                {
                    object[] d = photonEvent.CustomData as object[];
                    if (d != null && d.Length >= 1 && d[0] is string)
                        ClearRemovedResourceState((string)d[0]);
                    break;
                }
            case IMMEDIATE_ARRIVAL_EVENT:
                {
                    object[] d = photonEvent.CustomData as object[];
                    if (PhotonNetwork.IsMasterClient && d != null && d.Length >= 1 && d[0] is string)
                        StartCoroutine(HandleImmediateArrival((string)d[0]));
                    break;
                }
            case RESOURCE_EN_ROUTE_EVENT: // Keep compatibility with older emitters.
                {
                    object[] d = photonEvent.CustomData as object[];
                    if (d != null && d.Length >= 3)
                    {
                        ElementData injuct = UserDataManager.Instance.GetData(d[0] as string);
                        if (injuct != null) ShowSystemUpdate(d[2] as string, injuct.type.ToString());
                    }
                    break;
                }
            case RESOURCE_CANCELLED_EVENT: // Legacy notification only.
                {
                    object[] d = photonEvent.CustomData as object[];
                    if (d != null && d.Length >= 2)
                        Debug.Log($"NETWORK: arrival cancelled {d[1]} -> {d[0]}");
                    break;
                }
        }
    }

    private void ShowSystemUpdate(string message, string source)
    {
        if (SystemUpdateManager.Instance == null || string.IsNullOrWhiteSpace(message)) return;
        SystemUpdateManager.Instance.AddUpdate(message, SystemUpdateType.Inject, source);
    }

    private GameObject FindElementObject(string id)
    {
        return string.IsNullOrEmpty(id) || id == "Tutorial" ? null : GameObject.Find(id);
    }

    private VideoClip GetInjuctVideo(ElementType type)
    {
        foreach (InjuctVideoSetting item in injuctVideos)
            if (item.type == type) return item.videoClip;
        return null;
    }
}
