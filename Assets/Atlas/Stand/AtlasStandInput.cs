using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Atlas.Stand
{
    /// <summary>
    /// Basic desktop/mobile input: tap to select, drag to orbit, pinch/wheel to zoom.
    /// Gestures beginning over UI controls never manipulate the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasStandInput : MonoBehaviour
    {
        [SerializeField] private Camera sceneCamera;
        [SerializeField] private AtlasOrbitCamera orbitCamera;
        [SerializeField] private AtlasStandController stand;
        [SerializeField] private AtlasStandScreen screen;
        [SerializeField] private float tapThresholdPixels = 14f;

        private bool pointerActive;
        private bool blocked;
        private bool moved;
        private bool pinchActive;
        private bool touchGesture;
        private bool pinchConsumed;
        private Vector2 lastPosition;
        private Vector2 startPosition;
        private float pinchDistance;

        private void Update()
        {
            if (sceneCamera == null || orbitCamera == null || stand == null || screen == null)
                return;

            var touchscreen = Touchscreen.current;
            if (touchscreen != null && (touchGesture || AnyTouchPressed(touchscreen)))
            {
                touchGesture = true;
                HandleTouches(touchscreen);
            }
            else
            {
                HandleMouse();
            }
        }

        private static bool AnyTouchPressed(Touchscreen screen)
        {
            foreach (var finger in screen.touches)
                if (finger.press.isPressed) return true;
            return false;
        }

        private void HandleTouches(Touchscreen device)
        {
            TouchControl first = null, second = null;
            foreach (var finger in device.touches)
            {
                if (!finger.press.isPressed) continue;
                if (first == null) first = finger;
                else { second = finger; break; }
            }

            if (first == null)
            {
                EndPointer(lastPosition);
                pinchActive = false;
                touchGesture = false;
                pinchConsumed = false;
                return;
            }

            var firstPosition = first.position.ReadValue();
            if (!pointerActive) BeginPointer(firstPosition);

            if (second != null)
            {
                moved = true;
                pinchConsumed = true;
                var secondPosition = second.position.ReadValue();
                var currentDistance = Vector2.Distance(firstPosition, secondPosition);
                if (!pinchActive)
                {
                    pinchActive = true;
                    blocked |= screen.IsOverControls(secondPosition);
                }
                else if (!blocked)
                {
                    orbitCamera.ZoomByPixels(currentDistance - pinchDistance);
                }
                pinchDistance = currentDistance;
                lastPosition = firstPosition;
                return;
            }

            if (pinchActive)
            {
                // Do not accidentally select a structure when lifting one pinch finger.
                moved = true;
                pinchActive = false;
            }

            MovePointer(firstPosition);
        }

        private void HandleMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            var position = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) BeginPointer(position);
            if (mouse.leftButton.isPressed && pointerActive) MovePointer(position);
            if (mouse.leftButton.wasReleasedThisFrame) EndPointer(position);
            if (!screen.IsOverControls(position))
                orbitCamera.ZoomByPixels(mouse.scroll.ReadValue().y * 0.15f);
        }

        private void BeginPointer(Vector2 position)
        {
            pointerActive = true;
            blocked = screen.IsOverControls(position);
            moved = false;
            startPosition = position;
            lastPosition = position;
        }

        private void MovePointer(Vector2 position)
        {
            if (!pointerActive) return;
            var delta = position - lastPosition;
            if (Vector2.Distance(startPosition, position) > tapThresholdPixels)
                moved = true;
            if (!blocked && !pinchActive && !pinchConsumed && moved)
                orbitCamera.RotateByPixels(delta);
            lastPosition = position;
        }

        private void EndPointer(Vector2 position)
        {
            if (!pointerActive) return;
            if (!blocked && !moved && !pinchConsumed && !screen.IsOverControls(position))
            {
                var ray = sceneCamera.ScreenPointToRay(position);
                if (Physics.Raycast(ray, out var hit, 100f))
                    stand.TrySelectHit(hit.collider);
            }

            pointerActive = false;
            blocked = false;
            moved = false;
        }
    }
}
