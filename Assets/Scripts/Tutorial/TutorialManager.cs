
using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using System.Reflection;
using UnityEngine.SceneManagement;
public class TutorialManager : MonoBehaviour
{

    public enum ActionState { None, Wait, Confirm, Question }

    [Serializable]
    public class TutorialStep
    {
        public Transform targetObject;

        [Tooltip("Outline used as the highlight")]
        public Outline highlight;

        [TextArea(2, 5)]
        public string instruction;

        [Tooltip("World-space offset from the target")]
        public Vector3 panelOffset = new Vector3(0, 0.3f, 0);

        [Tooltip("Next stays locked until the player drops an icon on the Top-Down view")]
        public bool requireDrop;

        [NonSerialized] public bool completed;

        [Tooltip("Activated when this step is shown, hidden when leaving it (e.g. the tutorial inject)")]
        public GameObject showOnEnter;

        [Tooltip("With Require Drop: the icon must land on this. Leave empty to accept a drop anywhere.")]
        public RectTransform dropTarget;

        [Tooltip("Extra pixels of forgiveness around the drop target")]
        public float dropTolerance = 30f;

        [Header("When the drop succeeds")]
        [Tooltip("Object to hide when the drop succeeds (the unrevealed inject icon)")]
        public GameObject hideOnReveal;

        [Tooltip("Object to show when the drop succeeds (the revealed inject icon)")]
        public GameObject showOnReveal;

        [Tooltip("Messages posted to the Information panel, in order")]
        public string[] systemUpdates;

        [Tooltip("The 'source' label the real injects use (the inject type name)")]
        public string updateSource = "Generic";

        [Tooltip("Extra objects to show when the drop succeeds (e.g. the Action panel contents)")]
        public GameObject[] extraShowOnReveal;

        [Header("Timed step")]
        [Tooltip("If above 0, Next stays hidden this many seconds after the step appears")]
        public float waitSeconds;

        [Tooltip("Posted to the Information panel when the wait finishes (uses Update Source)")]
        public string[] updatesAfterWait;

        [Header("Click requirement")]
        [Tooltip("Next stays hidden until the player clicks any one of these buttons")]
        public Button[] completeOnClick;

        [Header("Action panel")]
        [Tooltip("Action panel state shown when the drop succeeds")]
        public ActionState actionOnReveal;

        [Tooltip("Action panel state shown when the wait finishes")]
        public ActionState actionAfterWait;

        [Tooltip("What the Action panel shows while on this step. None = Action panel hidden.")]
        public ActionState actionOnEnter;
    }

    [Header("Instruction UI")]
    [Tooltip("Root object to show/hide (TutorialUI)")]
    [SerializeField] private GameObject instructionPanel;
    [Tooltip("The visible panel that actually gets moved (TutorialPanel)")]
    [SerializeField] private RectTransform panelToMove;
    [SerializeField] private TMP_Text instructionText;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button backButton;
    [SerializeField] private Button skipButton;

    [Header("Action Panel")]
    [Tooltip("The ActionManager component (on the object named 'Action')")]
    [SerializeField] private ActionManager actionManager;
    [Tooltip("The tutorial inject. Given to ActionManager as the active icon.")]
    [SerializeField] private GameObject tutorialInject;

    [Header("Tutorial Settings")]
    [SerializeField] private TutorialStep[] steps;

    private int currentStepIndex = -1;
    private Canvas rootCanvas;
    private Coroutine waitRoutine;
    private Button[] subscribedButtons;

    private SystemUpdateManager sceneUpdateManager;
    private bool displayHooked;

    private void Awake()
    {
        rootCanvas = panelToMove.GetComponentInParent<Canvas>().rootCanvas;
    }

    private void Start()
    {
        // Connect the buttons automatically.
        nextButton.onClick.AddListener(NextStep);
        backButton.onClick.AddListener(PreviousStep);
        skipButton.onClick.AddListener(EndTutorial);

        // Make sure no highlights are visible initially.
        HideAllHighlights();
        instructionPanel.SetActive(false);

        StartTutorial();
    }

    private void LateUpdate()
    {
        // Keep the instruction panel near the current target
        // even if the target moves.
        if (currentStepIndex >= 0 &&
            currentStepIndex < steps.Length)
        {
            UpdatePanelPosition();
        }
    }

    public void StartTutorial()
    {
        HideAllHighlights();

        foreach (TutorialStep s in steps)
            s.completed = false;

        if (steps == null || steps.Length == 0)
            return;

        currentStepIndex = 0;
        ShowStep(currentStepIndex);
    }

    private void ShowStep(int index)
    {
        TutorialStep step = steps[index];

        // Show the instruction panel.
        instructionPanel.SetActive(true);

        if (step.showOnEnter != null)
        {
            step.showOnEnter.SetActive(true);
        }

        // Update instruction text.
        instructionText.text = step.instruction;

        SetNextVisible(!NeedsCompletion(step) || step.completed);

        //Hide back button on first step
        if (backButton != null)
        {
            backButton.gameObject.SetActive(index > 0);
        }

        // Activate this step's highlight.
        if (step.highlight != null)
        {
            step.highlight.enabled=true;
        }

        //Changes next button text to finish on last step of tutorial
        TMP_Text nextLabel = nextButton.GetComponentInChildren<TMP_Text>(true);
        if (nextLabel != null)
        {
            nextLabel.text = (index == steps.Length - 1) ? "Finish" : "Next";
        }

        // Move the instruction panel near the target.
        UpdatePanelPosition();

        StartStepRequirements(step);
        ApplyEnterActionState(step);

        Debug.Log($"Step {index} | requireDrop={step.requireDrop} | " +
                $"highlight={(step.highlight != null ? step.highlight.name + " enabled=" + step.highlight.enabled : "NONE")}");
    }

    private void UpdatePanelPosition()
    {
        TutorialStep step = steps[currentStepIndex];
        if (step.targetObject == null) return;

        // Use the visual center of the target, not its pivot.
        Vector3 targetCenter = step.targetObject.position;
        if (step.targetObject is RectTransform targetRect)
            targetCenter = targetRect.TransformPoint(targetRect.rect.center);

        // Scale the offset so it matches the Canvas Scaler.
        Vector3 scaledOffset = step.panelOffset * rootCanvas.scaleFactor;
        panelToMove.position = targetCenter + scaledOffset;

        ClampToScreen();
    }

    private void ClampToScreen()
    {
        // Works for Screen Space - Overlay.
        Vector3[] corners = new Vector3[4];
        panelToMove.GetWorldCorners(corners);

        float minX = corners[0].x, minY = corners[0].y;
        float maxX = corners[2].x, maxY = corners[2].y;

        Vector3 shift = Vector3.zero;
        if (minX < 0) shift.x = -minX;
        else if (maxX > Screen.width) shift.x = Screen.width - maxX;

        if (minY < 0) shift.y = -minY;
        else if (maxY > Screen.height) shift.y = Screen.height - maxY;

        panelToMove.position += shift;
    }

    public void NextStep()
    {
        if (currentStepIndex < 0)
            return;

        // Hide the current highlight.
        //TutorialStep currentStep = steps[currentStepIndex];

        //if (currentStep.highlight != null)
        //{
        //    currentStep.highlight.enabled = false;
        //}
        HideCurrentHighlight();

        // Advance to the next step.
        currentStepIndex++;

        if (currentStepIndex < steps.Length)
        {
            ShowStep(currentStepIndex);
        }
        else
        {
            EndTutorial();
        }
    }

    public void EndTutorial()
    {
        StopStepRequirements();
        HideAllHighlights();
        instructionPanel.SetActive(false);
        SetNextVisible(true);
        if (actionManager != null)
            actionManager.TurnOffAll();
        foreach (TutorialStep s in steps)
            HideStepObject(s);
        currentStepIndex = -1;
    }

    private void HideAllHighlights()
    {
        if (steps == null)
            return;

        foreach (TutorialStep step in steps)
        {
            if (step.highlight != null)
            {
                step.highlight.enabled = false;
            }
        }
    }

    private void OnDestroy()
    {
        StopStepRequirements();
        if (nextButton != null)
        {
            nextButton.onClick.RemoveListener(NextStep);
        }
        if (backButton != null)
        {
            backButton.onClick.RemoveListener(PreviousStep);
        }
        if (skipButton != null)
        {
            skipButton.onClick.RemoveListener(EndTutorial);
        }
    }

    public void PreviousStep()
    {
        if (currentStepIndex <= 0)
        {
            return;
        }

        HideCurrentHighlight();
        currentStepIndex--;
        ShowStep(currentStepIndex);
    }

    private void HideCurrentHighlight()
    {
        StopStepRequirements();
        TutorialStep step = steps[currentStepIndex];
        if (step.highlight != null)
            step.highlight.enabled = false;

        HideStepObject(step);
    }

    private void OnEnable()
    {
        DragAndDrop.DroppedOnTopDown += OnItemDropped;
    }

    private void OnDisable()
    {
        DragAndDrop.DroppedOnTopDown -= OnItemDropped;
    }

    private void OnItemDropped(Bounds droppedBounds)
    {
        if (currentStepIndex < 0 || currentStepIndex >= steps.Length)
            return;

        TutorialStep step = steps[currentStepIndex];
        if (!step.requireDrop || step.completed)
            return;

        // If the step has a target, the icon has to land on it.
        if (step.dropTarget != null)
        {
            Bounds target = GetWorldBounds(step.dropTarget);
            target.Expand(step.dropTolerance * 2f);
            if (!target.Intersects(droppedBounds))
                return;
        }

        step.completed = true;
        PlayDropResult(step);
        SetNextVisible(true);
    }

    private void PlayDropResult(TutorialStep step)
    {
        // Reveal the inject.
        if (step.hideOnReveal != null)
            step.hideOnReveal.SetActive(false);

        if (step.showOnReveal != null)
            step.showOnReveal.SetActive(true);

        if (step.extraShowOnReveal != null)
        {
            foreach (GameObject obj in step.extraShowOnReveal)
            {
                if (obj != null)
                    obj.SetActive(true);
            }
        }

        // Information panel messages.
        PostUpdates(step.systemUpdates, step.updateSource);
        ApplyActionState(step.actionOnReveal);
    }

    private bool NeedsCompletion(TutorialStep step)
    {
        return step.requireDrop
            || step.waitSeconds > 0f
            || (step.completeOnClick != null && step.completeOnClick.Length > 0);
    }

    private void StartStepRequirements(TutorialStep step)
    {
        StopStepRequirements();

        if (step.completed)
            return;

        if (step.waitSeconds > 0f)
            waitRoutine = StartCoroutine(WaitThenComplete(step));

        if (step.completeOnClick != null && step.completeOnClick.Length > 0)
        {
            foreach (Button b in step.completeOnClick)
            {
                if (b != null)
                    b.onClick.AddListener(OnStepButtonClicked);
            }
            subscribedButtons = step.completeOnClick;
        }
    }

    private void StopStepRequirements()
    {
        if (waitRoutine != null)
        {
            StopCoroutine(waitRoutine);
            waitRoutine = null;
        }

        if (subscribedButtons != null)
        {
            foreach (Button b in subscribedButtons)
            {
                if (b != null)
                    b.onClick.RemoveListener(OnStepButtonClicked);
            }
            subscribedButtons = null;
        }
    }

    private IEnumerator WaitThenComplete(TutorialStep step)
    {
        yield return new WaitForSeconds(step.waitSeconds);

        PostUpdates(step.updatesAfterWait, step.updateSource);
        ApplyActionState(step.actionAfterWait);
        step.completed = true;
        SetNextVisible(true);
        waitRoutine = null;
    }

    private void OnStepButtonClicked()
    {
        if (currentStepIndex < 0 || currentStepIndex >= steps.Length)
            return;

        TutorialStep step = steps[currentStepIndex];
        if (step.completed)
            return;

        step.completed = true;
        SetNextVisible(true);
    }

    private SystemUpdateDisplay sceneDisplay;
    private System.Reflection.MethodInfo displayAddMethod;

    private bool EnsureSceneDisplay()
    {
        if (sceneDisplay != null && displayAddMethod != null)
            return true;

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            sceneDisplay = root.GetComponentInChildren<SystemUpdateDisplay>(true);
            if (sceneDisplay != null)
                break;
        }

        if (sceneDisplay == null)
        {
            Debug.LogWarning("TutorialManager: no SystemUpdateDisplay found in the Tutorial scene.");
            return false;
        }

        // The display's AddUpdate is private, so look it up by name.
        displayAddMethod = typeof(SystemUpdateDisplay).GetMethod(
            "AddUpdate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        if (displayAddMethod == null)
        {
            Debug.LogWarning("TutorialManager: SystemUpdateDisplay.AddUpdate not found.");
            return false;
        }

        return true;
    }

    private void PostUpdates(string[] messages, string source)
    {
        if (messages == null || messages.Length == 0)
            return;

        if (!EnsureSceneDisplay())
            return;

        foreach (string message in messages)
        {
            if (string.IsNullOrWhiteSpace(message))
                continue;

            var data = new SystemUpdateData(message, SystemUpdateType.Inject, source);
            Debug.Log($"Tutorial sending '{message}' to display '{sceneDisplay.name}' " +
                      $"(scene '{sceneDisplay.gameObject.scene.name}')");
            try
            {
                displayAddMethod.Invoke(sceneDisplay, new object[] { data });
            }
            catch (System.Exception e)
            {
                Debug.LogError("Tutorial display call failed: " + (e.InnerException ?? e));
            }
        }
    }

    private void ApplyActionState(ActionState state)
    {
        if (actionManager == null || state == ActionState.None)
            return;

        // ActionManager needs an active icon for its templates and buttons.
        if (tutorialInject != null)
            actionManager.SetActiveIcon(tutorialInject);

        if (state == ActionState.Wait)
            actionManager.TurnOnWait();
        else if (state == ActionState.Confirm)
            actionManager.TurnOnConfirm();
        else if (state == ActionState.Question)
            actionManager.TurnOnTempelate();
    }

    private void ApplyEnterActionState(TutorialStep step)
    {
        if (actionManager == null)
            return;

        ActionState state = step.actionOnEnter;

        // Coming back to a finished step: restore what it showed once done.
        if (step.completed)
        {
            if (step.requireDrop && step.actionOnReveal != ActionState.None)
                state = step.actionOnReveal;

            if (step.waitSeconds > 0f && step.actionAfterWait != ActionState.None)
                state = step.actionAfterWait;
        }

        if (state == ActionState.None)
            actionManager.TurnOffAll();
        else
            ApplyActionState(state);
    }

    private void SetNextVisible(bool visible)
    {
        nextButton.gameObject.SetActive(visible);
    }

    private void HideStepObject(TutorialStep step)
    {
        if (step.showOnEnter != null)
            step.showOnEnter.SetActive(false);
    }

    private Bounds GetWorldBounds(RectTransform rect)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Bounds b = new Bounds(corners[0], Vector3.zero);
        for (int i = 1; i < 4; i++) b.Encapsulate(corners[i]);
        return b;
    }

    private SystemUpdateManager FindSceneUpdateManager()
    {
        if (sceneUpdateManager != null)
            return sceneUpdateManager;

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            SystemUpdateManager found = root.GetComponentInChildren<SystemUpdateManager>(true);
            if (found != null)
            {
                sceneUpdateManager = found;
                HookSceneUpdateDisplay(found);
                return found;
            }
        }

        sceneUpdateManager = SystemUpdateManager.Instance;
        HookSceneUpdateDisplay(sceneUpdateManager);
        return sceneUpdateManager;
    }

    // Connects this scene's SystemUpdateDisplay to this scene's SystemUpdateManager,
    // regardless of what SystemUpdateManager.Instance points at.
    private void HookSceneUpdateDisplay(SystemUpdateManager manager)
    {
        if (displayHooked || manager == null)
            return;

        SystemUpdateDisplay display = null;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            display = root.GetComponentInChildren<SystemUpdateDisplay>(true);
            if (display != null)
                break;
        }

        if (display == null)
        {
            Debug.LogWarning("TutorialManager: no SystemUpdateDisplay found in this scene.");
            return;
        }

        // The display's handler is private, so grab it by name.
        MethodInfo handler = typeof(SystemUpdateDisplay).GetMethod(
            "AddUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

        if (handler == null)
        {
            Debug.LogWarning("TutorialManager: could not find SystemUpdateDisplay.AddUpdate.");
            return;
        }

        var callback = (System.Action<SystemUpdateData>)Delegate.CreateDelegate(
            typeof(System.Action<SystemUpdateData>), display, handler);

        // Remove first so it can never be subscribed twice.
        manager.OnUpdateAdded -= callback;
        manager.OnUpdateAdded += callback;
        displayHooked = true;
    }

    public void ReturnToLobby()
    {
        Debug.Log("Tutorial: Return to Lobby clicked");

        Scene lobby = SceneManager.GetSceneByName("Lobby");
        if (!lobby.IsValid() || !lobby.isLoaded)
        {
            Debug.LogWarning("Tutorial: Lobby scene is not loaded, so there is nothing to return to.");
            return;
        }

        // Make the Lobby the active scene again, then close the Tutorial scene.
        SceneManager.SetActiveScene(lobby);
        SceneManager.UnloadSceneAsync(gameObject.scene);
    }
}
