using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MythRivals.Game
{
    /// <summary>Ayudas para construir la interfaz por código. Referencia: 1080 x 1920.</summary>
    public static class Ui
    {
        public static readonly Color Dark = Art.Hex("241a35"), Panel = Art.Hex("3a2b55"), Cream = Art.Hex("fff4dc"),
            Gold = Art.Hex("ffc83d"), Blue = Art.Hex("3f8cff"), Red = Art.Hex("f0524f"), Green = Art.Hex("3fb56b"), Purple = Art.Hex("8e5bc7");
        private static Font font;
        private static Font Font => font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Box(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.gameObject.layer = parent.gameObject.layer;
            r.anchorMin = anchorMin; r.anchorMax = anchorMax; r.pivot = pivot;
            r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        /// <summary>Caja anclada a un punto del padre: (0,0) abajo izquierda, (1,1) arriba derecha.</summary>
        public static RectTransform At(Transform parent, string name, float ax, float ay, float x, float y, float w, float h)
        {
            var a = new Vector2(ax, ay);
            return Box(parent, name, a, a, a, new Vector2(x, y), new Vector2(w, h));
        }

        public static RectTransform Fill(Transform parent, string name) =>
            Box(parent, name, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        public static Image Paint(this RectTransform r, Color c, string sprite = "panel", bool raycast = false)
        {
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = Art.Get(sprite);
            i.type = sprite == "panel" ? Image.Type.Sliced : Image.Type.Simple;
            i.color = c;
            i.raycastTarget = raycast;
            i.preserveAspect = sprite != "panel" && sprite != "cuadro";
            return i;
        }

        public static Text Write(this RectTransform r, string text, int size, Color c, TextAnchor align = TextAnchor.MiddleCenter, bool bold = true, bool outline = false)
        {
            var t = r.gameObject.AddComponent<Text>();
            t.font = Font; t.text = text; t.fontSize = size; t.color = c; t.alignment = align;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (outline)
            {
                var o = r.gameObject.AddComponent<Outline>();
                o.effectColor = Art.Ink; o.effectDistance = new Vector2(3, -3);
            }
            return t;
        }

        public static Button Click(this RectTransform r, Action action)
        {
            var b = r.gameObject.AddComponent<Button>();
            var img = r.GetComponent<Image>();
            img.raycastTarget = true;
            b.targetGraphic = img;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => action());
            return b;
        }

        public static RectTransform TextButton(Transform parent, string text, Color c, float ax, float ay, float x, float y, float w, float h, int size, Action action)
        {
            var r = At(parent, "Boton " + text, ax, ay, x, y, w, h);
            r.Paint(c);
            r.Click(action);
            Fill(r, "Texto").Write(text, size, Color.white, outline: true);
            return r;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                t.GetChild(i).gameObject.SetActive(false);
                UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
            }
        }
    }

    /// <summary>Recibe toques y arrastres sobre el tablero (ratón o dedo, vía Input System).</summary>
    public sealed class BoardInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<Vector2> Down, Drag, Up;
        private int pointer = int.MinValue;

        public void OnPointerDown(PointerEventData e)
        {
            if (pointer != int.MinValue) return; // un solo dedo a la vez
            pointer = e.pointerId;
            Down?.Invoke(e.position);
        }
        public void OnDrag(PointerEventData e) { if (e.pointerId == pointer) Drag?.Invoke(e.position); }
        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != pointer) return;
            pointer = int.MinValue;
            Up?.Invoke(e.position);
        }
    }
}
