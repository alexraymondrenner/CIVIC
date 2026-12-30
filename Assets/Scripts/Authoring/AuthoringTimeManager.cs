using Photon.Pun.Demo.PunBasics;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class AuthoringTimeManager : MonoBehaviour
{

  
     private float duration = 3600f;
     private float currentTime = 0f;
     private float playbackSpeed = 60f;
     private bool isPlaying = false;

    public float CurrentTime => currentTime;
    public float Duration => duration;
    public bool IsPlaying => isPlaying;

    public float Progress => duration > 0
        ? currentTime / duration : 0f;

    public event Action<float> OnTimeChanged;
    public event Action<bool> OnPlaybackStateChanged;
    public event Action<float> OnTimeSeeked;

    [SerializeField] GameObject EventIcon, IconContanier;
    private Dictionary<string, GameObject> eventIcons = new Dictionary<string, GameObject>();
    // Start is called before the first frame update
    void Start()
    {
        
    }



    private void Update()
    {
        if (!isPlaying) return;

        currentTime = Mathf.Clamp(
            currentTime + Time.unscaledDeltaTime * playbackSpeed,
            0f, duration);

        OnTimeChanged?.Invoke(currentTime);

        if (currentTime >= duration)
            Pause();
    }
    public void Play()
    {
        if (duration <= 0f) return;

        if (currentTime >= duration)
            SetTime(0f);

        isPlaying = true;
        OnPlaybackStateChanged?.Invoke(isPlaying);
    }

    public void Pause()
    {
        isPlaying = false;
        OnPlaybackStateChanged?.Invoke(isPlaying);
    }

    public void TogglePlayPause()
    {
        if (isPlaying)
            Pause();
        else
            Play();
    }

    public void SetTimeEvent(string eventID, float time)
    {
        if (!eventIcons.TryGetValue(eventID, out GameObject EI))
        {
            EI = Instantiate(EventIcon, IconContanier.transform, false);

            RectTransform rect = EI.GetComponent<RectTransform>();

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            eventIcons.Add(eventID, EI);
        }

        Slider slider = EI.GetComponent<Slider>();

        slider.maxValue = Duration;
        slider.SetValueWithoutNotify(time);
    }

    public void SetTime(float time)
    {
        currentTime = Mathf.Clamp(time, 0f, duration);

        OnTimeSeeked?.Invoke(currentTime);
        OnTimeChanged?.Invoke(currentTime);
    }

    /*public void SetDuration(float newDuration)
    {
        duration = Mathf.Max(0f, newDuration);
        SetTime(currentTime);

        if (currentTime >= duration)
            Pause();
    }*/
}
