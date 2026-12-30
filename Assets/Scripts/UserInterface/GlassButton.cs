using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// Put this on the root "Button" object (the one with Image + Button).
/// Set glowColor per button (e.g. green for Download, red for Delete).
[RequireComponent(typeof(RectTransform))]
public class GlassButton : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("References")]
    public Image glow;
    public Image rim;
    public Image iconBadge;

    [Header("Colors")]
    public Color glowColor = new Color(0.2f, 0.9f, 0.5f, 1f);
    public Color badgeColor = new Color(0.2f, 0.9f, 0.5f, 1f);

    [Header("Glow alpha")]
    [Range(0, 1)] public float idleGlow = 0.35f;
    [Range(0, 1)] public float hoverGlow = 0.75f;

    [Header("Animation")]
    public float hoverScale = 1.05f;
    public float pressScale = 0.97f;
    public float speed = 12f;

    Vector3 baseScale = Vector3.one;
    float targetScale = 1f; // multiplier on top of baseScale
    float targetGlow;
    float targetRim = 0.4f;
    bool hovering, pressed;

    void Awake()
    {
        baseScale = transform.localScale;
        targetGlow = idleGlow;
        ApplyColors();
    }

    void OnValidate() { ApplyColors(); }

    void ApplyColors()
    {
        if (glow) { var c = glowColor; c.a = idleGlow; glow.color = c; }
        if (iconBadge) iconBadge.color = badgeColor;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime * speed;

        Vector3 target = baseScale * targetScale;
        transform.localScale = Vector3.Lerp(transform.localScale, target, dt);

        if (glow)
        {
            var c = glow.color;
            c.r = glowColor.r; c.g = glowColor.g; c.b = glowColor.b;
            c.a = Mathf.Lerp(c.a, targetGlow, dt);
            glow.color = c;
        }
        if (rim)
        {
            var c = rim.color;
            c.a = Mathf.Lerp(c.a, targetRim, dt);
            rim.color = c;
        }
    }

    void Refresh()
    {
        targetScale = pressed ? pressScale : (hovering ? hoverScale : 1f);
        targetGlow = hovering || pressed ? hoverGlow : idleGlow;
        targetRim = hovering || pressed ? 0.75f : 0.4f;
    }

    public void OnPointerEnter(PointerEventData e) { hovering = true; Refresh(); }
    public void OnPointerExit(PointerEventData e) { hovering = false; pressed = false; Refresh(); }
    public void OnPointerDown(PointerEventData e) { pressed = true; Refresh(); }
    public void OnPointerUp(PointerEventData e) { pressed = false; Refresh(); }
}