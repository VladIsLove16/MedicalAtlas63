using Atlas.Stand;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Atlas.Prototype
{
    /// <summary>Mouse and multi-touch scene interactions, excluding all active Canvas panels.</summary>
    [DisallowMultipleComponent]
    public sealed class AtlasPrototypeInput : MonoBehaviour
    {
        [SerializeField] private Camera sceneCamera;
        [SerializeField] private AtlasOrbitCamera orbitCamera;
        [SerializeField] private AtlasPrototypeController controller;
        [SerializeField] private AtlasPrototypeScreen screen;
        [SerializeField] private float tapThresholdPixels = 15f;

        private bool pointerActive;
        private bool blocked;
        private bool moved;
        private bool pinchActive;
        private bool pinchConsumed;
        private bool touchGesture;
        private Vector2 last;
        private Vector2 start;
        private float lastPinchDistance;

        private void Update()
        {
            if (sceneCamera == null || orbitCamera == null ||
                controller == null || screen == null) return;

            var touch = Touchscreen.current;
            if (touch != null && (touchGesture || HasPressedTouch(touch)))
            {
                touchGesture = true;
                HandleTouch(touch);
            }
            else HandleMouse();
        }

        private static bool HasPressedTouch(Touchscreen device)
        {
            foreach (var t in device.touches)
                if (t.press.isPressed) return true;
            return false;
        }

        private void HandleTouch(Touchscreen device)
        {
            TouchControl first = null;
            TouchControl second = null;
            foreach (var t in device.touches)
            {
                if (!t.press.isPressed) continue;
                if (first == null) first = t;
                else { second = t; break; }
            }

            if (first == null)
            {
                End(last);
                touchGesture = false;
                pinchActive = false;
                pinchConsumed = false;
                return;
            }

            var current = first.position.ReadValue();
            if (!pointerActive) Begin(current);

            if (second != null)
            {
                pinchConsumed = true;
                moved = true;
                var secondPosition = second.position.ReadValue();
                var d = Vector2.Distance(current, secondPosition);
                if (!pinchActive)
                {
                    blocked |= screen.IsOverControls(secondPosition);
                    pinchActive = true;
                }
                else if (!blocked)
                    orbitCamera.ZoomByPixels(d - lastPinchDistance);
                lastPinchDistance = d;
                last = current;
                return;
            }

            if (pinchActive) { pinchActive = false; moved = true; }
            Move(current);
        }

        private void HandleMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            var position = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) Begin(position);
            if (mouse.leftButton.isPressed && pointerActive) Move(position);
            if (mouse.leftButton.wasReleasedThisFrame) End(position);
            if (!screen.IsOverControls(position))
                orbitCamera.ZoomByPixels(mouse.scroll.ReadValue().y * 0.15f);
        }

        private void Begin(Vector2 position)
        {
            pointerActive = true;
            blocked = screen.IsOverControls(position);
            moved = false;
            pinchConsumed = false;
            start = last = position;
        }

        private void Move(Vector2 position)
        {
            if (!pointerActive) return;
            var delta = position - last;
            if (Vector2.Distance(start, position) > tapThresholdPixels) moved = true;
            if (!blocked && moved && !pinchActive && !pinchConsumed)
                orbitCamera.RotateByPixels(delta);
            last = position;
        }

        private void End(Vector2 position)
        {
            if (!pointerActive) return;
            if (!blocked && !moved && !pinchConsumed && !screen.IsOverControls(position))
            {
                var ray = sceneCamera.ScreenPointToRay(position);
                if (Physics.Raycast(ray, out var hit, 100f))
                    controller.TrySelectHit(hit.collider);
            }
            pointerActive = false;
            blocked = false;
            moved = false;
        }
    }
}
