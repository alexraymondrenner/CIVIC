using Photon.Pun;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

public enum TimedSimulationEventType
{
    SystemMessage,
    PlayVideo,
    StopVideo,
    StartPublishing,
    SpawnInject
}

[Serializable]
public class TimedSimulationEvent
{
    [Header("General")]
    [Tooltip("Optional name used only to make the Inspector easier to read.")]
    public string eventName;

    [Tooltip("Seconds from simulation start.")]
    public float eventTime;

    public TimedSimulationEventType eventType;

    [Header("System Message")]
    [TextArea]
    public string message;

    [Header("Video")]
    public VideoClip videoClip;

    [Header("Inject")]
    public ElementType elementType;
    [Tooltip("Whether this inject should use the General icon.")]
    public bool isGeneralIcon = true;
    public Vector2 positionRatio = new Vector2(0.5f, 0.5f);
    public UserType correctPlayerType;
    public UserType playerTypeAssigned;
    public float timeResolve;
}

public class TimedEventManager : MonoBehaviourPunCallbacks
{
    [Header("Simulation Events")]
    [SerializeField]
    private List<TimedSimulationEvent> events = new List<TimedSimulationEvent>();

    [Header("Full-Screen Video UI")]
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private GameObject fullScreenVideoPanel;
    [SerializeField] private VideoPlayer videoPlayer;

   // private GameObject GameManager_Authoring;

    private SimulationTimeManager simulationTimeManager;
    private GameManager gameManager;
    private Transform addedElements;

    private int currentEventIndex = 0;

    // Queue clips in the order their PlayVideo events are triggered.
    private readonly Queue<VideoClip> videoQueue = new Queue<VideoClip>();

    // A video is active even while it is preparing or paused.
    private bool videoInProgress = false;
    private bool videoPrepared = false;
    private bool videoPlaybackRequested = false;

    private void Start()
    {
        simulationTimeManager = GetComponent<SimulationTimeManager>();
        gameManager = GetComponent<GameManager>();

        if (simulationTimeManager == null)
        {
            Debug.LogError(
                "TimedEventManager could not find SimulationTimeManager."
            );
        }

        if (gameManager == null)
        {
            Debug.LogError(
                "TimedEventManager could not find GameManager."
            );
        }

        GameObject addedElementObject = GameObject.Find("AddedElement");

        if (addedElementObject != null)
        {
            addedElements = addedElementObject.transform;
        }
        else
        {
            Debug.LogError(
                "TimedEventManager could not find AddedElement."
            );
        }

        // Sort events by simulation time.
        events.Sort((a, b) => a.eventTime.CompareTo(b.eventTime));

        currentEventIndex = 0;

        if (videoPlayer != null)
        {
            videoPlayer.playOnAwake = false;
        }

        if (fullScreenVideoPanel != null)
        {
            fullScreenVideoPanel.SetActive(false);
        }
    }

    private void Update()
    {
        // Check video playback even while the simulation is paused.
        UpdateVideoPlayback();

        if (simulationTimeManager == null)
            return;

        if (!simulationTimeManager.HasStarted)
            return;

        if (!simulationTimeManager.IsRunning)
            return;

        double elapsedTime = simulationTimeManager.ElapsedTime;

        // Use while so missed events are caught up if a frame skips
        // across more than one event time.
        while (currentEventIndex < events.Count &&
               elapsedTime >= events[currentEventIndex].eventTime)
        {
            ExecuteEvent(events[currentEventIndex]);
            currentEventIndex++;
        }
    }

    // =========================================================
    // EXECUTE TIMED EVENT
    // =========================================================

    private void ExecuteEvent(TimedSimulationEvent simulationEvent)
    {
        if (simulationEvent == null)
            return;

        Debug.Log(
            $"Timed Event: {simulationEvent.eventName} | " +
            $"Type: {simulationEvent.eventType} | " +
            $"Time: {simulationEvent.eventTime}"
        );

        switch (simulationEvent.eventType)
        {
            case TimedSimulationEventType.SystemMessage:
                // Message is handled below.
                break;

            case TimedSimulationEventType.PlayVideo:
                ShowFullScreenVideo(simulationEvent.videoClip);
                break;

            case TimedSimulationEventType.StopVideo:
                HideFullScreenVideo();
                break;

            case TimedSimulationEventType.StartPublishing:
                StartPublishing();
                break;

            case TimedSimulationEventType.SpawnInject:
                SpawnIcon(
                    simulationEvent.elementType,
                    simulationEvent.positionRatio,
                    simulationEvent.isGeneralIcon,
                    simulationEvent.correctPlayerType,
                    simulationEvent.playerTypeAssigned,
                    simulationEvent.timeResolve

                );
                break;

            default:
                Debug.LogWarning(
                    $"Unknown TimedSimulationEventType: {simulationEvent.eventType}"
                );
                break;
        }

        // Every event can optionally display a system message.
        if (!string.IsNullOrWhiteSpace(simulationEvent.message))
        {
            ShowSystemMessage(simulationEvent.message);
        }
    }

    // =========================================================
    // SYSTEM MESSAGE
    // =========================================================

    private void ShowSystemMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        if (SystemUpdateManager.Instance == null)
            return;

        SystemUpdateManager.Instance.AddUpdate(
            message,
            SystemUpdateType.General
        );
    }

    // =========================================================
    // START PUBLISHING
    // =========================================================

    private void StartPublishing()
    {
        if (gameManager == null)
            return;

        /*
         * Runs on every client.
         *
         * Each user may have created local icons before publishing
         * begins, so each client publishes its own existing icons.
         */
        gameManager.SetStartPublish(true);

        Debug.Log("Publishing enabled.");
    }

    // =========================================================
    // QUEUE FULL-SCREEN VIDEO
    // =========================================================

    public void ShowFullScreenVideo(VideoClip clipToPlay)
    {
        if (fullScreenVideoPanel == null || videoPlayer == null)
        {
            Debug.LogError("Missing fullScreenVideoPanel or VideoPlayer.");
            return;
        }

        if (clipToPlay == null)
        {
            Debug.LogError("ShowFullScreenVideo called without a VideoClip.");
            return;
        }

        videoQueue.Enqueue(clipToPlay);

        // If another clip is active or the simulation is paused,
        // the new clip stays in the queue.
        UpdateVideoPlayback();
    }

    private bool CanPlayVideo()
    {
        return simulationTimeManager == null ||
               (simulationTimeManager.HasStarted &&
                simulationTimeManager.IsRunning);
    }

    private void UpdateVideoPlayback()
    {
        bool canPlay = CanPlayVideo();

        if (!videoInProgress)
        {
            if (canPlay && videoQueue.Count > 0)
            {
                PlayNextVideo();
            }

            return;
        }

        // Preparation may complete while the simulation is paused.
        if (!videoPrepared || videoPlaybackRequested == canPlay)
            return;

        videoPlaybackRequested = canPlay;

        if (canPlay)
        {
            // Resume from the current video position.
            videoPlayer.Play();
        }
        else
        {
            videoPlayer.Pause();
        }
    }

    private void PlayNextVideo()
    {
        if (videoInProgress || !CanPlayVideo() || videoQueue.Count == 0)
            return;

        VideoClip clipToPlay = videoQueue.Dequeue();

        // Mark this clip active BEFORE Prepare() so subsequent requests
        // cannot interrupt a clip that has not started playing yet.
        videoInProgress = true;
        videoPrepared = false;
        videoPlaybackRequested = false;

        if (targetCanvas != null)
        {
            fullScreenVideoPanel.transform.SetParent(
                targetCanvas.transform,
                false
            );
        }

        RectTransform rt =
            fullScreenVideoPanel.GetComponent<RectTransform>();

        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        videoPlayer.playOnAwake = false;
        fullScreenVideoPanel.SetActive(true);

        videoPlayer.isLooping = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.source = VideoSource.VideoClip;
        videoPlayer.clip = clipToPlay;

        videoPlayer.prepareCompleted -= OnVideoPrepared;
        videoPlayer.errorReceived -= OnVideoError;
        videoPlayer.loopPointReached -= OnVideoFinished;

        videoPlayer.prepareCompleted += OnVideoPrepared;
        videoPlayer.errorReceived += OnVideoError;
        videoPlayer.loopPointReached += OnVideoFinished;

        videoPlayer.Prepare();
    }

    // =========================================================
    // VIDEO CALLBACKS
    // =========================================================

    private void OnVideoPrepared(VideoPlayer vp)
    {
        if (vp != videoPlayer || !videoInProgress)
            return;

        vp.prepareCompleted -= OnVideoPrepared;
        videoPrepared = true;

        Debug.Log($"Video prepared: {vp.clip?.name}");

        // Play only if the simulation is currently running.
        UpdateVideoPlayback();
    }

    private void OnVideoFinished(VideoPlayer vp)
    {
        if (vp != videoPlayer || !videoInProgress)
            return;

        Debug.Log($"Video finished: {vp.clip?.name}");
        CompleteCurrentVideo();
    }

    private void OnVideoError(VideoPlayer vp, string message)
    {
        if (vp != videoPlayer || !videoInProgress)
            return;

        Debug.LogError($"VideoPlayer error ({vp.clip?.name}): {message}");

        // Skip the failed clip so the queue does not get stuck.
        CompleteCurrentVideo();
    }

    private void CompleteCurrentVideo()
    {
        StopCurrentVideo();

        if (videoQueue.Count > 0 && CanPlayVideo())
        {
            // Keep the panel open and prepare the next queued clip.
            PlayNextVideo();
        }
        else if (fullScreenVideoPanel != null)
        {
            fullScreenVideoPanel.SetActive(false);
        }
    }

    private void StopCurrentVideo()
    {
        videoInProgress = false;
        videoPrepared = false;
        videoPlaybackRequested = false;

        if (videoPlayer != null)
        {
            videoPlayer.prepareCompleted -= OnVideoPrepared;
            videoPlayer.errorReceived -= OnVideoError;
            videoPlayer.loopPointReached -= OnVideoFinished;

            videoPlayer.Stop();
        }
    }

    // =========================================================
    // EXPLICIT STOP / HIDE
    // =========================================================

    public void HideFullScreenVideo()
    {
        // A StopVideo event cancels the entire video sequence.
        videoQueue.Clear();
        StopCurrentVideo();

        if (fullScreenVideoPanel != null)
        {
            fullScreenVideoPanel.SetActive(false);
        }
    }

    // =========================================================
    // SPAWN INJUCT
    // =========================================================

    private void SpawnIcon(
     ElementType type,
     Vector2 positionRatio,
     bool isGeneralIcon,
     UserType correctResource,
     UserType TargetTo,
     float TimeResolve
 )
    {
        /*
         * Every client reaches the timed SpawnInject event,
         * but only the Master creates the shared injuct.
         */
        if (!PhotonNetwork.IsMasterClient)
            return;

        if (addedElements == null)
        {
            Debug.LogError(
                "Cannot spawn injuct because AddedElements is null."
            );

            return;
        }

        if (gameManager == null)
        {
            Debug.LogError(
                "Cannot spawn injuct because GameManager is null."
            );

            return;
        }

        if (UserDataManager.Instance == null)
        {
            Debug.LogError(
                "Cannot spawn injuct because UserDataManager is null."
            );

            return;
        }

        string elementId = Guid.NewGuid().ToString();

        GameObject prefab =
            Resources.Load<GameObject>("General");

        if (prefab == null)
        {
            Debug.LogError(
                $"Could not load General prefab for {type}."
            );

            return;
        }

        GameObject newIcon = Instantiate(prefab);

        newIcon.name = elementId;
        newIcon.transform.SetParent(
            addedElements,
            true
        );

        ElementAttributes attributes =
            newIcon.GetComponent<ElementAttributes>();

        if (attributes == null)
        {
            Debug.LogError(
                "General prefab does not contain ElementAttributes."
            );

            Destroy(newIcon);
            return;
        }

        // Create the local data that will then be published.
        UserDataManager.Instance.CreateData(
            elementId,
            attributes
        );

        ElementData target =
            UserDataManager.Instance.GetData(elementId);

        if (target == null)
        {
            Destroy(newIcon);
            return;
        }

        UserDataManager.Instance.SetPos(
            elementId,
            positionRatio
        );

        UserDataManager.Instance.SetGeneralInjuct(elementId, isGeneralIcon);

        UserDataManager.Instance.SetType(
            elementId,
            type
        );


        attributes.SyncTypeFromElementData(target);

        gameManager.ApplyElementTemplate(
            newIcon,
            type,
            !isGeneralIcon
        );

        UserDataManager.Instance.SetValue(elementId, "Correct Resource", correctResource.ToString());

        UserDataManager.Instance.SetValue(elementId, "Target To", TargetTo.ToString());

        UserDataManager.Instance.SetValue(elementId, "TimeResolve", TimeResolve.ToString());

        DragAndDrop dragAndDrop =
            newIcon.GetComponent<DragAndDrop>();

        if (dragAndDrop != null)
        {
            dragAndDrop.UpdateDragging(true);
            dragAndDrop.SpawnPrefab();
        }

        // Publish the injuct to everyone.
        gameManager.PublishElement(
            newIcon.transform
        );
    }


    private string GetValue(ElementData data, string key)
    {
        int index = data.text.IndexOf(key);

        if (index >= 0 && index < data.value.Count)
        {
            return data.value[index];
        }

        return "";
    }

    public void publicElement() {


        foreach (Transform i  in addedElements)
        {

            ElementData element = UserDataManager.Instance.GetData(i.name);

            TimedSimulationEvent newEvent = new TimedSimulationEvent();

            // General information
            newEvent.eventName = "Inject Pop Up";
            newEvent.elementType = element.type;
            newEvent.positionRatio = element.posRatio;
            newEvent.message = "Inject showing.";
            // Event timing
            float.TryParse(
                GetValue(element, "Event Timing"),
                out newEvent.eventTime
            );

            // Assigned role
            Enum.TryParse<UserType>(
                GetValue(element, "Target To"),
                out newEvent.playerTypeAssigned
            );

            // Correct resource
            Enum.TryParse<UserType>(
                GetValue(element, "Correct Resource"),
                out newEvent.correctPlayerType
            );

            // Resolution time
            float.TryParse(
                GetValue(element, "TimeResolve"),
                out newEvent.timeResolve
            );

            newEvent.eventType = TimedSimulationEventType.SpawnInject;

            events.Add(newEvent);
        }

        // Sort events by simulation time
        events.Sort((a, b) => a.eventTime.CompareTo(b.eventTime));
    }

    public void Import()
    {
        string path = Path.Combine(
            Application.persistentDataPath,
            "SimulationData.json"
        );
        if (!File.Exists(path))
        {
            Debug.LogError("Simulation file not found: " + path);
            return;
        }
        string json = File.ReadAllText(path);

        SimulationData data =
            JsonUtility.FromJson<SimulationData>(json);

        if (data == null || data.elements == null)
        {
            Debug.LogError("Invalid simulation data.");
            return;
        }


        //Duration
        //GameManager_Authoring.GetComponent<AuthoringTimeManager>().SetDuration(data.totalTime);

        //events.Clear();//add to the original timeline
        //Happy Video
        TimedSimulationEvent H_Video_Event = new TimedSimulationEvent();
        H_Video_Event.eventName = "HappyVideo";
        H_Video_Event.message = "Happy Video Play";
        H_Video_Event.eventType = TimedSimulationEventType.PlayVideo;
        H_Video_Event.eventTime = data.v_h_Time;
        H_Video_Event.videoClip = Resources.Load<VideoClip>("Videos/Scenario 2 - Storm and Aftermath");
        events.Add(H_Video_Event);

        //Deracho Video
        TimedSimulationEvent D_Video_Event = new TimedSimulationEvent();
        D_Video_Event.eventName = "Derecho Happened";
        D_Video_Event.message = "Derecho has passed through Farmers Market.";
        D_Video_Event.eventType = TimedSimulationEventType.PlayVideo;
        D_Video_Event.eventTime = data.v_d_Time;
        D_Video_Event.videoClip = Resources.Load<VideoClip>("Videos/Scenario 2 - Storm and Aftermath");
        events.Add(D_Video_Event);

        foreach (ElementData element in data.elements)
        {
            TimedSimulationEvent newEvent = new TimedSimulationEvent();

            // General information
            newEvent.eventName = "Inject Pop Up";
            newEvent.elementType = element.type;
            newEvent.positionRatio = element.posRatio;
            newEvent.message = "Inject showing.";
            // Event timing
            float.TryParse(
                GetValue(element, "Event Timing"),
                out newEvent.eventTime
            );

           
            // Assigned role
            Enum.TryParse<UserType>(
                GetValue(element, "Target To"),
                out newEvent.playerTypeAssigned
            );

            // Correct resource
            Enum.TryParse<UserType>(
                GetValue(element, "Correct Resource"),
                out newEvent.correctPlayerType
            );

            // Resolution time
            float.TryParse(
                GetValue(element, "TimeResolve"),
                out newEvent.timeResolve
            );

            newEvent.eventType = TimedSimulationEventType.SpawnInject;

            events.Add(newEvent);
        }

        // Sort events by simulation time
        events.Sort((a, b) => a.eventTime.CompareTo(b.eventTime));

        currentEventIndex = 0;

        Debug.Log($"Successfully imported {events.Count} events.");

        //Debug.Log($"Total Time: {data.totalTime}");
        Debug.Log($"H Time: {data.v_h_Time}");
        Debug.Log($"D Time: {data.v_d_Time}");
    }

}