using System;
using UnityEngine;

namespace Evolution.Viewing
{
    /// <summary>
    /// Right/left mouse drag: orbit. Middle drag: pan. Scroll: zoom. G: show/hide the ground (to see the roots).
    /// Free camera (designer tool 3): WASD or the arrow keys glide across the land (Shift: faster), Q/E lower and raise the
    /// view. V flies: the camera looks with the mouse and WASD moves where it looks, over any biome and into caves.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        public Vector3 target = new Vector3(0, 3, 0);
        public float distance = 14f;
        public float yaw = 35f;
        public float pitch = 12f;
        public float minDistance = 2f, maxDistance = 60f;
        public GameObject ground;

        [Tooltip("Free flight (V): the camera is where you are; WASD moves along the view.")]
        public bool flying;
        [Tooltip("Metres a second when flying (scroll changes it).")]
        public float flySpeed = 6f;

        /// <summary>Set by UI each frame while the mouse is over a panel.</summary>
        public static bool BlockInput;
        /// <summary>Set by the game: moves a wanted camera point to an allowed one (inside the world, above ground or in a cave).</summary>
        public static Func<Vector3, Vector3> Keep;
        /// <summary>Set by the game: the ground height under a point (the gliding view follows it).</summary>
        public static Func<Vector3, float> GroundAt;

        /// <summary>The keyboard moved the view this frame (the game stops following then).</summary>
        public bool KeyMoved { get; private set; }

        bool _dragging;

        void Start() => Apply();

        void LateUpdate()
        {
            KeyMoved = false;
            bool typing = GUIUtility.keyboardControl != 0;
            if (!typing && Input.GetKeyDown(KeyCode.V)) SetFlying(!flying);

            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) _dragging = !BlockInput;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) _dragging = false;

            if (_dragging && (Input.GetMouseButton(0) || Input.GetMouseButton(1)))
            {
                yaw += Input.GetAxis("Mouse X") * 4f;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 4f, flying ? -89f : -60f, flying ? 89f : 85f);
            }
            if (_dragging && Input.GetMouseButton(2) && !flying)
            {
                float k = distance * 0.01f;
                target -= transform.right * Input.GetAxis("Mouse X") * k * 4f + transform.up * Input.GetAxis("Mouse Y") * k * 4f;
            }
            float scroll = BlockInput ? 0f : Input.mouseScrollDelta.y;
            if (scroll != 0)
            {
                if (flying) flySpeed = Mathf.Clamp(flySpeed * Mathf.Pow(1.15f, scroll), 0.5f, 200f);
                else distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, scroll), minDistance, maxDistance);
            }

            if (!typing) Keys();
            if (ground != null && !typing && Input.GetKeyDown(KeyCode.G)) ground.SetActive(!ground.activeSelf);

            Apply();
        }

        void Keys()
        {
            float fwd = 0f, side = 0f, up = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) fwd += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) fwd -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) side += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) side -= 1f;
            if (Input.GetKey(KeyCode.E)) up += 1f;
            if (Input.GetKey(KeyCode.Q)) up -= 1f;
            if (fwd == 0f && side == 0f && up == 0f) return;
            KeyMoved = true;
            float fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 3f : 1f;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (flying)
            {
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                target += (rot * Vector3.forward * fwd + rot * Vector3.right * side + Vector3.up * up) * flySpeed * fast * dt;
            }
            else
            {
                // Glide across the land: the speed grows with how far out the view is.
                var flat = Quaternion.Euler(0f, yaw, 0f);
                float speed = Mathf.Max(2f, distance * 0.9f) * fast;
                target += (flat * Vector3.forward * fwd + flat * Vector3.right * side) * speed * dt;
                target.y += up * speed * 0.5f * dt;
                if (GroundAt != null && up == 0f)
                {
                    // The point looked at stays near the ground below it, so the view rolls over hills and valleys.
                    float g = GroundAt(target) + 1f;
                    target.y = Mathf.Lerp(target.y, g, 1f - Mathf.Exp(-4f * dt));
                }
            }
        }

        /// <summary>Starts or stops flying, keeping the camera where it is.</summary>
        public void SetFlying(bool on)
        {
            if (on == flying) return;
            if (on) { target = transform.position; distance = 0f; }
            else { distance = Mathf.Clamp(12f, minDistance, maxDistance); target = transform.position + transform.forward * distance; }
            flying = on;
            Apply();
        }

        public void Apply()
        {
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
            float d = flying ? 0f : distance;
            Vector3 pos = target - rot * Vector3.forward * d;
            if (Keep != null)
            {
                var kept = Keep(pos);
                if (flying) target = kept;
                pos = kept;
            }
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
