using UnityEngine;
using UnityEngine.EventSystems;

public class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private GameObject tooltip;

    public void OnPointerEnter(PointerEventData eventData)
    {
        tooltip.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        tooltip.SetActive(false);
    }

    private void OnDisable()
    {
        // Prevents a stuck tooltip if the button is hidden while hovered
        // (for example when the tutorial ends).
        if (tooltip != null)
            tooltip.SetActive(false);
    }
}