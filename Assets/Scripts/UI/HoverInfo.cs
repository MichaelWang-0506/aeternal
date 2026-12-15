using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Aeternal.UI
{
    /// <summary>Calls back when the pointer enters and leaves this UI element, for hover information.</summary>
    public class HoverInfo : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>Called when the pointer comes onto the element.</summary>
        public Action onEnter;
        /// <summary>Called when the pointer leaves the element, or the element is switched off.</summary>
        public Action onExit;

        public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();

        public void OnPointerExit(PointerEventData eventData) => onExit?.Invoke();

        void OnDisable() => onExit?.Invoke();
    }
}
