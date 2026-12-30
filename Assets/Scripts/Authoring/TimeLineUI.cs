using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class TimeLineUI : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler
{
    [Header("UI References")]
    [SerializeField] private Slider timeSlider;
    [SerializeField] private TMP_Text timeText; 
    [SerializeField] private Image playPauseImage;

    [SerializeField] private AuthoringTimeManager TimeManager;

    private bool isDragging;
    private bool wasPlaying;

    private void Start()
    {

        timeSlider.minValue = 0f;
        timeSlider.maxValue = TimeManager.Duration;
        timeSlider.wholeNumbers = false;

        timeSlider.onValueChanged.AddListener(OnSliderChanged);

        TimeManager.OnTimeChanged += UpdateTimelineUI;
        TimeManager.OnPlaybackStateChanged += UpdatePlaybackUI;

        UpdateTimelineUI(TimeManager.CurrentTime);
        UpdatePlaybackUI(TimeManager.IsPlaying);
    }

    private void OnSliderChanged(float value)
    {
        TimeManager.SetTime(value);
    }

    private void UpdateTimelineUI(float time)
    {
        timeSlider.maxValue = TimeManager.Duration;

        timeSlider.SetValueWithoutNotify(time);

        timeText.text = 
        $"{Mathf.FloorToInt(time / 60f):00}:{Mathf.FloorToInt(time % 60f):00}";

        //+ " / " + FormatTime(TimeManager.Duration);
    }

    private void UpdatePlaybackUI(bool isPlaying)
    {
        playPauseImage.sprite = isPlaying ? Resources.Load<Sprite>("Icon/Pause"): Resources.Load<Sprite>("Icon/Play");
    }

  

    public void OnPointerDown(PointerEventData eventData)
    {
        if (isDragging) return;

        isDragging = true;
        wasPlaying = TimeManager.IsPlaying;

        TimeManager.Pause();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!isDragging) return;

        isDragging = false;

        if (wasPlaying && TimeManager.CurrentTime < TimeManager.Duration)
            TimeManager.Play();
    }

   

    private void OnDestroy()
    {
        if (TimeManager == null) return;

        timeSlider.onValueChanged.RemoveListener(OnSliderChanged);

        TimeManager.OnTimeChanged -= UpdateTimelineUI;
        TimeManager.OnPlaybackStateChanged -= UpdatePlaybackUI;
    }
}