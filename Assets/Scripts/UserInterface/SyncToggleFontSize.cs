using UnityEngine;
using TMPro;

public class SyncToggleFontSize : MonoBehaviour
{
    private TMP_Text[] toggleLabels;

    private void Update()
    {

        toggleLabels=this.gameObject.GetComponentsInChildren<TMP_Text>();
        if (toggleLabels == null || toggleLabels.Length == 0)
            return;

        // Find the smallest auto-calculated font size
        float smallestSize = float.MaxValue;

        foreach (TMP_Text label in toggleLabels)
        {
            label.enableAutoSizing = true;
            if (label == null) continue;

            label.ForceMeshUpdate();

            if (label.fontSize < smallestSize)
                smallestSize = label.fontSize;
        }

        if (smallestSize == float.MaxValue)
            return;

        // Apply the smallest font size to all labels
        foreach (TMP_Text label in toggleLabels)
        {
            if (label == null) continue;

            label.enableAutoSizing = false;
            label.fontSize = smallestSize;
        }
    }
}