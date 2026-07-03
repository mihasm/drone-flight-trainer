using UnityEngine;

/// <summary>
/// Gimbal-style camera that sits at the FPV mount but decouples its aim from the
/// drone body, mimicking a real DJI gimbal.
///
/// Controls (DJI RC) — the back wheels are RATE controls: the wheel's resting
/// (centered) position means "no motion", and the further it is deflected the
/// faster the camera moves. Letting the wheel return to center stops the motion
/// and holds the current angle/zoom.
///   - Left back wheel  -> tilt rate. Full deflection = <see cref="maxTiltRate"/>
///     deg/s, up to the <see cref="minTiltAngle"/>/<see cref="maxTiltAngle"/> limits.
///     Default: deflect one way to tilt up, the other to tilt down (flip with
///     <see cref="invertTilt"/> if your wheel reads the opposite way).
///   - Right back wheel -> zoom rate. Default: toward one end zooms in (up to
///     <see cref="maxZoom"/>x), toward the other zooms out back to 1x (flip with
///     <see cref="invertZoom"/>).
///   - <see cref="modeToggleKey"/> (keyboard) -> switch stabilization mode.
///
/// Modes:
///   - HorizonStabilized (default): the horizon stays level no matter how the drone
///     rolls left/right; the set tilt angle is held in world space, so pitching the
///     drone forward/back does not change the shot.
///   - Locked (FPV): the camera rolls with the drone (no horizon stabilization), but
///     the set tilt angle is still held against the drone's forward/back pitch.
///
/// In both modes yaw always follows the drone heading, and the tilt angle is a
/// world-space pitch independent of how the drone is pitched.
///
/// When no RC is connected the wheels are emulated from the keyboard so the rig can
/// be tested in the editor (Up/Down = tilt, =/- = zoom).
/// </summary>
[RequireComponent(typeof(Camera))]
public class GimbalCamera : MonoBehaviour
{
    public enum GimbalMode
    {
        HorizonStabilized,
        Locked
    }

    [Header("References")]
    [Tooltip("Drone the gimbal is mounted on. Auto-resolved to the parent (or the " +
             "Player-tagged object) when left empty.")]
    public Transform droneTransform;

    [Header("Tilt (left back wheel = rate)")]
    public float minTiltAngle = -90f;   // fully down
    public float maxTiltAngle = 60f;    // up
    [Tooltip("Tilt speed at full wheel deflection, degrees/second.")]
    public float maxTiltRate = 20f;
    [Tooltip("Flip if pushing the wheel tilts the camera the wrong way.")]
    public bool invertTilt = false;

    [Header("Zoom (right back wheel = rate)")]
    [Tooltip("Field of view at 1x (no zoom).")]
    public float wideFov = 60f;
    [Tooltip("Maximum zoom magnification (2 = 2x, i.e. half the 1x FOV).")]
    public float maxZoom = 2f;
    [Tooltip("Zoom speed at full wheel deflection, magnification/second.")]
    public float maxZoomRate = 0.7f;
    [Tooltip("Flip if the wheel zooms the wrong way.")]
    public bool invertZoom = false;

    [Header("Input")]
    [Tooltip("Wheel readings smaller than this (centered) count as no motion.")]
    public float wheelDeadzone = 0.06f;

    [Header("Mode")]
    public GimbalMode mode = GimbalMode.HorizonStabilized;
    public KeyCode modeToggleKey = KeyCode.G;

    [Header("HUD")]
    public bool showHud = true;

    private Camera cam;
    private float tiltAngle;        // current world-space pitch command (+ = up)
    private float zoomFactor = 1f;  // current magnification (1 = wide)

    private GUIStyle hudTitleStyle;
    private GUIStyle hudLabelStyle;
    private GUIStyle hudValueStyle;
    private Texture2D hudPanelTex;
    private Texture2D hudBorderTex;
    private bool hudStylesReady;

    private void Awake()
    {
        cam = GetComponent<Camera>();
    }

    private void OnEnable()
    {
        if (cam == null)
        {
            cam = GetComponent<Camera>();
        }
        ResolveDrone();
        ApplyZoom();
    }

    private void Start()
    {
        DjiRcInput.EnsureExists();
        ResolveDrone();
    }

    private void ResolveDrone()
    {
        if (droneTransform != null)
        {
            return;
        }
        if (transform.parent != null)
        {
            droneTransform = transform.parent;
            return;
        }
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            droneTransform = player.transform;
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(modeToggleKey))
        {
            mode = mode == GimbalMode.HorizonStabilized ? GimbalMode.Locked : GimbalMode.HorizonStabilized;
        }

        ReadTilt();
        ReadZoom();
    }

    // Returns the wheel deflection in -1..1 (RC) or keyboard emulation, with the
    // centered deadzone removed so a resting wheel produces exactly zero.
    private float ReadWheel(string rcAxis, KeyCode posKey, KeyCode posKeyAlt, KeyCode negKey, KeyCode negKeyAlt)
    {
        float v;
        if (DjiRcInput.IsConnected())
        {
            v = DjiRcInput.GetAxisValue(rcAxis);
            if (Mathf.Abs(v) < wheelDeadzone)
            {
                return 0f;
            }
            // Rescale past the deadzone so control stays smooth from 0..1.
            float sign = Mathf.Sign(v);
            return sign * Mathf.Clamp01((Mathf.Abs(v) - wheelDeadzone) / (1f - wheelDeadzone));
        }

        v = 0f;
        if (Input.GetKey(posKey) || Input.GetKey(posKeyAlt)) v += 1f;
        if (Input.GetKey(negKey) || Input.GetKey(negKeyAlt)) v -= 1f;
        return v;
    }

    private void ReadTilt()
    {
        float input = ReadWheel("GimbalTilt", KeyCode.UpArrow, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.DownArrow);
        if (invertTilt)
        {
            input = -input;
        }
        tiltAngle += input * maxTiltRate * Time.deltaTime;
        tiltAngle = Mathf.Clamp(tiltAngle, Mathf.Min(minTiltAngle, maxTiltAngle), Mathf.Max(minTiltAngle, maxTiltAngle));
    }

    private void ReadZoom()
    {
        // Toward one end zooms IN (factor up), the other zooms OUT (factor down).
        float input = ReadWheel("Zoom", KeyCode.Equals, KeyCode.KeypadPlus, KeyCode.Minus, KeyCode.KeypadMinus);
        // RC convention: deflecting toward 0 (negative axis) zooms in.
        float zoomInRate = -input;
        if (invertZoom)
        {
            zoomInRate = -zoomInRate;
        }
        zoomFactor += zoomInRate * maxZoomRate * Time.deltaTime;
        zoomFactor = Mathf.Clamp(zoomFactor, 1f, Mathf.Max(1f, maxZoom));
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        if (cam != null)
        {
            cam.fieldOfView = wideFov / Mathf.Max(0.0001f, zoomFactor);
        }
    }

    private void LateUpdate()
    {
        if (droneTransform == null)
        {
            ResolveDrone();
            if (droneTransform == null)
            {
                return;
            }
        }

        float yaw = droneTransform.eulerAngles.y;
        // Tilt angle is + = up; Unity pitch is + = nose-down, so negate.
        float pitch = -tiltAngle;
        float roll = mode == GimbalMode.Locked ? droneTransform.eulerAngles.z : 0f;

        transform.rotation = Quaternion.Euler(pitch, yaw, roll);
    }

    private void OnGUI()
    {
        if (!showHud)
        {
            return;
        }

        EnsureHudStyles();

        const float pad = 12f;
        const float panelW = 196f;
        const float panelH = 86f;
        float x = Screen.width - panelW - 16f;
        float y = 16f;

        Rect panel = new Rect(x, y, panelW, panelH);
        GUI.DrawTexture(panel, hudPanelTex);
        DrawBorder(panel, hudBorderTex);

        float left = x + pad;
        float contentW = panelW - pad * 2f;
        float cy = y + pad;

        GUI.Label(new Rect(left, cy, contentW, 18f), "GIMBAL CAM", hudTitleStyle);
        cy += 22f;

        GUI.Label(new Rect(left, cy, 60f, 16f), "Tilt", hudLabelStyle);
        GUI.Label(new Rect(left + 56f, cy, contentW - 56f, 16f),
            string.Format("{0:0}°", Mathf.Round(tiltAngle)), hudValueStyle);
        cy += 18f;

        GUI.Label(new Rect(left, cy, 60f, 16f), "Mode", hudLabelStyle);
        string modeText = mode == GimbalMode.HorizonStabilized ? "HORIZON LOCK" : "FPV (locked)";
        GUI.Label(new Rect(left + 56f, cy, contentW - 56f, 16f), modeText, hudValueStyle);
        cy += 18f;

        GUI.Label(new Rect(left, cy, 60f, 16f), "Zoom", hudLabelStyle);
        GUI.Label(new Rect(left + 56f, cy, contentW - 56f, 16f),
            string.Format("{0:0.0}x", zoomFactor), hudValueStyle);
    }

    private void EnsureHudStyles()
    {
        if (hudStylesReady)
        {
            return;
        }

        hudPanelTex = SolidTexture(new Color(0.07f, 0.08f, 0.10f, 0.86f));
        hudBorderTex = SolidTexture(new Color(1f, 1f, 1f, 0.16f));

        hudTitleStyle = new GUIStyle
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        hudTitleStyle.normal.textColor = new Color(0.55f, 0.85f, 1f, 1f);

        hudLabelStyle = new GUIStyle
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft
        };
        hudLabelStyle.normal.textColor = new Color(0.7f, 0.74f, 0.8f, 1f);

        hudValueStyle = new GUIStyle
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        hudValueStyle.normal.textColor = Color.white;

        hudStylesReady = true;
    }

    private static Texture2D SolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private static void DrawBorder(Rect r, Texture2D tex)
    {
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), tex);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), tex);
        GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), tex);
        GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), tex);
    }
}
