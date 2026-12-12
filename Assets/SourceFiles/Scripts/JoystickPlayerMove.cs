using StarterAssets;
using UnityEngine;

// Two on-screen joysticks for the PlayerCapsule, made for WebGL (touch and mouse):
//   left  joystick -> move
//   right joystick -> turn left/right and look up/down
// Both can be used at the same time on a touch screen.
//
// Setup: add this component to PlayerCapsule. Leave the joystick fields empty to
// find them automatically: the joystick on the left half of the screen moves, the one
// on the right half looks. If there is no right-hand joystick, a mirrored copy of the
// left one is created at runtime.
[DisallowMultipleComponent]
public class JoystickPlayerMove : MonoBehaviour
{
    [Tooltip("Left joystick, for moving. Leave empty to find it automatically.")]
    public VariableJoystick joystick;
    [Tooltip("Right joystick, for looking. Leave empty to find or create it automatically.")]
    public VariableJoystick lookJoystick;
    [Tooltip("If there is no right-hand joystick, copy the left one to the right side.")]
    public bool createLookJoystick = true;

    [Header("Looking")]
    [Tooltip("Turns up/down. Leave empty to use the child called PlayerCameraRoot.")]
    public Transform cameraTarget;
    [Tooltip("Degrees per second at full stick.")]
    public float lookSpeed = 120f;
    public bool invertY = false;
    public float topClamp = 89f;
    public float bottomClamp = -89f;

    [Header("Web settings")]
    [Tooltip("Keep the mouse cursor free so the joysticks can be clicked in the browser.")]
    public bool keepCursorUnlocked = true;
    [Tooltip("Stop mouse movement from turning the camera (otherwise dragging a joystick also turns the view).")]
    public bool disableMouseLook = true;

    [Header("Used when there is no First/Third Person Controller")]
    public float moveSpeed = 4f;
    public float gravity = -15f;

    private StarterAssetsInputs _input;
    private CharacterController _controller;
    private MonoBehaviour _starterController;
    private bool _wasActive;
    private float _verticalVelocity;
    private float _pitch;

    private void Awake()
    {
        _input = GetComponent<StarterAssetsInputs>();
        _controller = GetComponent<CharacterController>();
        _starterController = GetComponent<FirstPersonController>();
        if (_starterController == null)
            _starterController = GetComponent<ThirdPersonController>();

        if (cameraTarget == null)
        {
            var fps = GetComponent<FirstPersonController>();
            if (fps != null && fps.CinemachineCameraTarget != null)
                cameraTarget = fps.CinemachineCameraTarget.transform;
            else
                cameraTarget = FindChild(transform, "PlayerCameraRoot");
        }
        if (cameraTarget != null)
            _pitch = NormalizeAngle(cameraTarget.localEulerAngles.x);

        FindJoysticks();

        if (_input != null)
        {
            // Joystick gives partial values, so let a small push mean a slow walk.
            _input.analogMovement = true;

            if (keepCursorUnlocked)
                _input.cursorLocked = false; // stops StarterAssetsInputs re-locking on focus
            if (disableMouseLook)
                _input.cursorInputForLook = false;
        }
    }

    private void Start()
    {
        UnlockCursor();
    }

    private void Update()
    {
        if (joystick != null)
        {
            Vector2 dir = joystick.Direction;

            // Starter Assets controllers only move the player from StarterAssetsInputs,
            // so feed that when one is present and enabled; otherwise move it ourselves.
            if (_input != null && _starterController != null && _starterController.enabled)
                FeedStarterAssets(dir);
            else
                MoveDirectly(dir);
        }

        if (lookJoystick != null)
            Look(lookJoystick.Direction);
    }

    // ---------- Joysticks ----------

    private void FindJoysticks()
    {
        Canvas.ForceUpdateCanvases(); // make sure UI positions are laid out before reading them
        var all = FindObjectsByType<VariableJoystick>(FindObjectsSortMode.None);

        foreach (var j in all)
        {
            if (j == joystick || j == lookJoystick) continue;
            bool onRight = ScreenX(j) > Screen.width * 0.5f;

            if (onRight && lookJoystick == null) lookJoystick = j;
            else if (!onRight && joystick == null) joystick = j;
        }

        if (joystick == null)
        {
            Debug.LogError($"{name}: no VariableJoystick found on the left of the screen. Add one to the Canvas or assign it here.", this);
            return;
        }

        if (lookJoystick == null && createLookJoystick)
            lookJoystick = CreateMirroredJoystick(joystick);
    }

    private static float ScreenX(Component c)
    {
        var rt = c.transform as RectTransform;
        if (rt == null) return c.transform.position.x;

        // Use the centre of the joystick's background (what the player sees).
        var j = c as Joystick;
        var bg = j != null ? FindChild(c.transform, "Background") as RectTransform : null;
        var target = bg != null ? bg : rt;

        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        Vector3 centre = (corners[0] + corners[2]) * 0.5f;

        var canvas = c.GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.WorldToScreenPoint(cam, centre).x;
    }

    // Copies the move joystick and flips the copy to the right side of the screen.
    private static VariableJoystick CreateMirroredJoystick(VariableJoystick source)
    {
        var copy = Instantiate(source.gameObject, source.transform.parent, false);
        copy.name = "Look Joystick";

        foreach (var rt in copy.GetComponentsInChildren<RectTransform>(true))
            MirrorX(rt);

        return copy.GetComponent<VariableJoystick>();
    }

    private static void MirrorX(RectTransform rt)
    {
        Vector2 min = rt.anchorMin, max = rt.anchorMax, pivot = rt.pivot, pos = rt.anchoredPosition;
        rt.anchorMin = new Vector2(1f - max.x, min.y);
        rt.anchorMax = new Vector2(1f - min.x, max.y);
        rt.pivot = new Vector2(1f - pivot.x, pivot.y);
        rt.anchoredPosition = new Vector2(-pos.x, pos.y);
    }

    // ---------- Moving ----------

    private void FeedStarterAssets(Vector2 dir)
    {
        bool active = dir.sqrMagnitude > 0f;

        // Only write while the stick is in use (plus one zero on release),
        // so keyboard input still works when the stick is idle.
        if (active || _wasActive)
            _input.MoveInput(dir);

        _wasActive = active;
    }

    private void MoveDirectly(Vector2 dir)
    {
        Vector3 move = (transform.right * dir.x + transform.forward * dir.y) * moveSpeed;

        if (_controller != null)
        {
            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;
            _controller.Move(move * Time.deltaTime);
        }
        else
        {
            transform.position += move * Time.deltaTime;
        }
    }

    // ---------- Looking ----------

    // Same as the First Person Controller: turn the body left/right,
    // tilt the camera target up/down.
    private void Look(Vector2 dir)
    {
        if (dir.sqrMagnitude <= 0f) return;

        float step = lookSpeed * Time.deltaTime;

        transform.Rotate(Vector3.up, dir.x * step, Space.World);

        if (cameraTarget != null)
        {
            float y = invertY ? -dir.y : dir.y;
            _pitch = Mathf.Clamp(_pitch - y * step, bottomClamp, topClamp);
            cameraTarget.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }
    }

    // ---------- Cursor (web) ----------

    // StarterAssetsInputs re-locks the cursor whenever the window/tab gets focus,
    // so undo that after focus changes and check every frame as a safety net.
    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus) UnlockCursor();
    }

    private void LateUpdate()
    {
        if (keepCursorUnlocked && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            UnlockCursor();
    }

    private void UnlockCursor()
    {
        if (!keepCursorUnlocked) return;
        if (_input != null) _input.cursorLocked = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // ---------- Helpers ----------

    private static Transform FindChild(Transform parent, string childName)
    {
        foreach (var t in parent.GetComponentsInChildren<Transform>(true))
            if (t.name == childName) return t;
        return null;
    }

    private static float NormalizeAngle(float a)
    {
        a %= 360f;
        return a > 180f ? a - 360f : a;
    }
}
