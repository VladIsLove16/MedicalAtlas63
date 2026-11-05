using UnityEngine;

namespace Atlas.Stand
{
    /// <summary>Camera-only movement; input gestures live in AtlasStandInput.</summary>
    [DisallowMultipleComponent]
    public sealed class AtlasOrbitCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 focalPoint = Vector3.zero;
        [SerializeField, Range(0.1f, 1f)] private float rotationSensitivity = 0.22f;
        [SerializeField] private float yaw = 20f;
        [SerializeField] private float pitch = 12f;
        [SerializeField] private float distance = 5f;
        [SerializeField] private float minimumDistance = 2.2f;
        [SerializeField] private float maximumDistance = 9f;

        private void Start() => Apply();

        public void RotateByPixels(Vector2 delta)
        {
            yaw += delta.x * rotationSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y * rotationSensitivity, -75f, 75f);
            Apply();
        }

        /// <summary>Positive delta zooms in.</summary>
        public void ZoomByPixels(float delta)
        {
            distance = Mathf.Clamp(distance - delta * 0.012f, minimumDistance, maximumDistance);
            Apply();
        }

        public void ResetView()
        {
            yaw = 20f;
            pitch = 12f;
            distance = 5f;
            Apply();
        }

        private void Apply()
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(
                focalPoint + rotation * new Vector3(0f, 0f, -distance),
                rotation);
        }
    }
}
