using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Zachet.Menu
{
    public sealed class MenuButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler, IPointerDownHandler, IPointerUpHandler
    {
        public MenuAudio audioFeedback;
        public RectTransform caption;
        public Outline outline;
        bool selected;
        bool hovered;
        bool Active => GetComponent<Selectable>().IsInteractable();
        public void OnPointerEnter(PointerEventData e) { hovered = true; if (Active && audioFeedback) audioFeedback.Hover(); Refresh(); }
        public void OnPointerExit(PointerEventData e) { hovered = false; Refresh(); }
        public void OnSelect(BaseEventData e) { selected = true; if (!hovered && Active && audioFeedback) audioFeedback.Hover(); Refresh(); }
        public void OnDeselect(BaseEventData e) { selected = false; Refresh(); }
        public void OnPointerDown(PointerEventData e) { if (caption && Active) caption.localPosition += Vector3.down * 2; }
        public void OnPointerUp(PointerEventData e) { if (caption) caption.anchoredPosition = Vector2.zero; }
        void OnDisable() { selected = hovered = false; if (caption) caption.anchoredPosition = Vector2.zero; Refresh(); }
        void Refresh() { if (outline) outline.enabled = false; }
    }
}
