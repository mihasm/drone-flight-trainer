using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

public class DjiRcInput : MonoBehaviour
{
    private class InputSnapshot
    {
        public bool connected;
        public float throttle;
        public float rudder;
        public float aileron;
        public float elevator;
        public int flightMode = 1;  // C/N/S switch: 0=Sport, 1=Normal, 2=Cinematic (raw modeRaw & 0x03); defaults to Normal
        public float gimbalTilt;
        public float zoom;
        public bool cameraSwitch;
        public bool restart;
        public bool score;
    }

    private static DjiRcInput instance;

    private const int RcDataPort = 40007;
    private static readonly byte[] TcpMagic = { 0x55, 0xCC, 0x30, 0x75 };

    private const int ChRh = 2;
    private const int ChRv = 3;
    private const int ChLv = 4;
    private const int ChLh = 5;
    private const int ChLw = 6;
    private const int ChRw = 7;

    private const int WrapCenter = 4;
    private const float AxisRange = 660.0f;

    private const int BtnRthMask = 0x0020;
    private const int BtnCamFullMask = 0x0040;
    private const int BtnRecMask = 0x0100;
    private const int BtnC1Mask = 0x0004;
    private const int BtnC2Mask = 0x0008;

    private static readonly byte[] Crc8Tab = {
        0x00,0x5e,0xbc,0xe2,0x61,0x3f,0xdd,0x83,0xc2,0x9c,0x7e,0x20,0xa3,0xfd,0x1f,0x41,
        0x9d,0xc3,0x21,0x7f,0xfc,0xa2,0x40,0x1e,0x5f,0x01,0xe3,0xbd,0x3e,0x60,0x82,0xdc,
        0x23,0x7d,0x9f,0xc1,0x42,0x1c,0xfe,0xa0,0xe1,0xbf,0x5d,0x03,0x80,0xde,0x3c,0x62,
        0xbe,0xe0,0x02,0x5c,0xdf,0x81,0x63,0x3d,0x7c,0x22,0xc0,0x9e,0x1d,0x43,0xa1,0xff,
        0x46,0x18,0xfa,0xa4,0x27,0x79,0x9b,0xc5,0x84,0xda,0x38,0x66,0xe5,0xbb,0x59,0x07,
        0xdb,0x85,0x67,0x39,0xba,0xe4,0x06,0x58,0x19,0x47,0xa5,0xfb,0x78,0x26,0xc4,0x9a,
        0x65,0x3b,0xd9,0x87,0x04,0x5a,0xb8,0xe6,0xa7,0xf9,0x1b,0x45,0xc6,0x98,0x7a,0x24,
        0xf8,0xa6,0x44,0x1a,0x99,0xc7,0x25,0x7b,0x3a,0x64,0x86,0xd8,0x5b,0x05,0xe7,0xb9,
        0x8c,0xd2,0x30,0x6e,0xed,0xb3,0x51,0x0f,0x4e,0x10,0xf2,0xac,0x2f,0x71,0x93,0xcd,
        0x11,0x4f,0xad,0xf3,0x70,0x2e,0xcc,0x92,0xd3,0x8d,0x6f,0x31,0xb2,0xec,0x0e,0x50,
        0xaf,0xf1,0x13,0x4d,0xce,0x90,0x72,0x2c,0x6d,0x33,0xd1,0x8f,0x0c,0x52,0xb0,0xee,
        0x32,0x6c,0x8e,0xd0,0x53,0x0d,0xef,0xb1,0xf0,0xae,0x4c,0x12,0x91,0xcf,0x2d,0x73,
        0xca,0x94,0x76,0x28,0xab,0xf5,0x17,0x49,0x08,0x56,0xb4,0xea,0x69,0x37,0xd5,0x8b,
        0x57,0x09,0xeb,0xb5,0x36,0x68,0x8a,0xd4,0x95,0xcb,0x29,0x77,0xf4,0xaa,0x48,0x16,
        0xe9,0xb7,0x55,0x0b,0x88,0xd6,0x34,0x6a,0x2b,0x75,0x97,0xc9,0x4a,0x14,0xf6,0xa8,
        0x74,0x2a,0xc8,0x96,0x15,0x4b,0xa9,0xf7,0xb6,0xe8,0x0a,0x54,0xd7,0x89,0x6b,0x35
    };

    private static readonly ushort[] Crc16Tab = {
        0x0000,0x1189,0x2312,0x329b,0x4624,0x57ad,0x6536,0x74bf,0x8c48,0x9dc1,0xaf5a,0xbed3,0xca6c,0xdbe5,0xe97e,0xf8f7,
        0x1081,0x0108,0x3393,0x221a,0x56a5,0x472c,0x75b7,0x643e,0x9cc9,0x8d40,0xbfdb,0xae52,0xdaed,0xcb64,0xf9ff,0xe876,
        0x2102,0x308b,0x0210,0x1399,0x6726,0x76af,0x4434,0x55bd,0xad4a,0xbcc3,0x8e58,0x9fd1,0xeb6e,0xfae7,0xc87c,0xd9f5,
        0x3183,0x200a,0x1291,0x0318,0x77a7,0x662e,0x54b5,0x453c,0xbdcb,0xac42,0x9ed9,0x8f50,0xfbef,0xea66,0xd8fd,0xc974,
        0x4204,0x538d,0x6116,0x709f,0x0420,0x15a9,0x2732,0x36bb,0xce4c,0xdfc5,0xed5e,0xfcd7,0x8868,0x99e1,0xab7a,0xbaf3,
        0x5285,0x430c,0x7197,0x601e,0x14a1,0x0528,0x37b3,0x263a,0xdecd,0xcf44,0xfddf,0xec56,0x98e9,0x8960,0xbbfb,0xaa72,
        0x6306,0x728f,0x4014,0x519d,0x2522,0x34ab,0x0630,0x17b9,0xef4e,0xfec7,0xcc5c,0xddd5,0xa96a,0xb8e3,0x8a78,0x9bf1,
        0x7387,0x620e,0x5095,0x411c,0x35a3,0x242a,0x16b1,0x0738,0xffcf,0xee46,0xdcdd,0xcd54,0xb9eb,0xa862,0x9af9,0x8b70,
        0x8408,0x9581,0xa71a,0xb693,0xc22c,0xd3a5,0xe13e,0xf0b7,0x0840,0x19c9,0x2b52,0x3adb,0x4e64,0x5fed,0x6d76,0x7cff,
        0x9489,0x8500,0xb79b,0xa612,0xd2ad,0xc324,0xf1bf,0xe036,0x18c1,0x0948,0x3bd3,0x2a5a,0x5ee5,0x4f6c,0x7df7,0x6c7e,
        0xa50a,0xb483,0x8618,0x9791,0xe32e,0xf2a7,0xc03c,0xd1b5,0x2942,0x38cb,0x0a50,0x1bd9,0x6f66,0x7eef,0x4c74,0x5dfd,
        0xb58b,0xa402,0x9699,0x8710,0xf3af,0xe226,0xd0bd,0xc134,0x39c3,0x284a,0x1ad1,0x0b58,0x7fe7,0x6e6e,0x5cf5,0x4d7c,
        0xc60c,0xd785,0xe51e,0xf497,0x8028,0x91a1,0xa33a,0xb2b3,0x4a44,0x5bcd,0x6956,0x78df,0x0c60,0x1de9,0x2f72,0x3efb,
        0xd68d,0xc704,0xf59f,0xe416,0x90a9,0x8120,0xb3bb,0xa232,0x5ac5,0x4b4c,0x79d7,0x685e,0x1ce1,0x0d68,0x3ff3,0x2e7a,
        0xe70e,0xf687,0xc41c,0xd595,0xa12a,0xb0a3,0x8238,0x93b1,0x6b46,0x7acf,0x4854,0x59dd,0x2d62,0x3ceb,0x0e70,0x1ff9,
        0xf78f,0xe606,0xd49d,0xc514,0xb1ab,0xa022,0x92b9,0x8330,0x7bc7,0x6a4e,0x58d5,0x495c,0x3de3,0x2c6a,0x1ef1,0x0f78
    };

    public bool directInputEnabled = true;
    public string controllerIp = "";
    public int controllerPort = RcDataPort;
    public bool autoDiscoverEnabled = true;
    public bool showDebugOverlay = true;
    public float reconnectDelaySeconds = 1.0f;
    public float discoveryRetryDelaySeconds = 5.0f;
    public float keepaliveIntervalSeconds = 0.05f;  // ~20 Hz, matches dji-rc-joystick.c (KEEPALIVE_INTERVAL_MS = 50). A sustained keepalive cadence keeps the RC streaming at ~9 Hz on one persistent connection; too slow (e.g. 100 ms) lets it fall back to the passive ~1-2 Hz trickle.
    public string playerPrefsIpKey = "djiRcIp";
    // Separate cache for the auto-discovered IP. Persisting it lets the next Play
    // connect directly (~150ms) instead of re-scanning the whole subnet (10-40s),
    // which is what made the RC look "not connected" right after pressing Play.
    public string discoveredIpPrefsKey = "djiRcDiscoveredIp";
    public int connectTimeoutMs = 150;  // per-reconnect connect cap (WiFi jitter headroom over the C ref's 100ms)
    public int discoveryConnectTimeoutMs = 250;
    public int discoveryProbeTimeoutMs = 350;
    public int discoveryProbeAttempts = 3;

    private readonly object stateLock = new object();
    private readonly byte[] readBuffer = new byte[8192];
    private readonly List<byte> streamBuffer = new List<byte>(8192);
    // Reused per-packet to avoid heap allocation in the hot parse path. Allocating a
    // fresh payload[] + InputSnapshot for every packet (×9/sec ×reconnects) feeds the
    // GC, and Unity's GC stops ALL managed threads — including this worker — which
    // shows up as periodic rate dips. RC payloads are ~17-32 bytes; 256 is ample.
    private readonly byte[] payloadScratch = new byte[256];
    private readonly InputSnapshot parseSnapshot = new InputSnapshot();

    private Thread workerThread;
    private volatile bool stopRequested;
    // References to whatever socket the worker is currently blocked on, so OnDestroy
    // can close them to unblock the thread immediately instead of waiting out a
    // multi-second subnet scan (the cause of the abandoned/zombie worker thread).
    private volatile Socket activeSocket;
    private volatile TcpClient activeProbeClient;
    // Set by the worker when it discovers an IP; consumed on the main thread in
    // Update() to write PlayerPrefs (PlayerPrefs is main-thread-only).
    private volatile string ipPendingPersist;
    // The IP the discovery worker is currently probing. Surfaced in the overlay's
    // SEARCHING line so the user can see the scan is making progress.
    private volatile string currentlyProbingIp;
    // Monotonic keepalive sequence that PERSISTS across reconnects, matching the C
    // reference's global ka_seq. Resetting it to 1 on every reconnect (the old local)
    // appears to confuse the RC's DUML session handling and makes it drop the socket
    // immediately, triggering the reconnect storms that pin the rate at ~4 Hz.
    private ushort keepaliveSequence = 1;
    private InputSnapshot latestSnapshot = new InputSnapshot();
    private InputSnapshot currentFrameSnapshot = new InputSnapshot();
    private bool previousCameraSwitch;
    private bool previousRestart;
    private bool previousScore;
    private bool currentCameraSwitch;
    private bool currentRestart;
    private bool currentScore;
    private bool controllerIpWasDiscovered;
    private int consecutiveConnectFailures;
    // Counts back-to-back connections that were accepted but delivered ZERO packets
    // before the RC closed them. A sustained run is the signature of contention for
    // the RC's single data slot (another client — a leaked worker, the DJI app, or a
    // second tool — already holds it), where the RC accept-then-FIN-closes every new
    // connection. Used to throttle reconnects so we stop deepening the storm.
    private int consecutiveEmptyConnections;
    private bool streamingActive;
    private long lastRateTicks;
    private int lastRatePackets;
    private float lastMeasuredHz;
    private long nextDiscoveryTicksUtc;
    private string lastDisconnectReason = "";
    private string lastDiscoveredIp = "";
    private int connectionAttempts;
    private int successfulConnections;
    private int parsedRcPackets;
    private int tcpFramesSeen;
    private long lastPacketTicksUtc;
    private Vector2 overlayAnchor = new Vector2(18, 18);

    // ---- Debug overlay (cached IMGUI styling, built once on first OnGUI) ----
    private bool overlayStylesReady;
    private Texture2D overlayPanelTex;
    private Texture2D overlayBorderTex;
    private Texture2D overlayBarTrackTex;
    private Texture2D overlayBarFillTex;
    private Texture2D overlayPillOnTex;
    private Texture2D overlayPillOffTex;
    private Texture2D overlayPillWaitTex;
    private Texture2D overlayPillIdleTex;
    private GUIStyle overlayTitleStyle;
    private GUIStyle overlayPillStyle;
    private GUIStyle overlayDetailStyle;
    private GUIStyle overlayHzStyle;
    private GUIStyle overlayUnitStyle;
    private GUIStyle overlayAxisLabelStyle;
    private GUIStyle overlayAxisValueStyle;

    // True when a DJI RC is actively streaming this frame. Callers can use this to
    // avoid requesting RC-only axes (e.g. "GimbalTilt"/"Zoom") that have no Unity
    // Input Manager mapping, which would otherwise throw from the Input.GetAxis
    // fallback in GetAxisValue.
    public static bool IsConnected()
    {
        return instance != null && instance.currentFrameSnapshot.connected;
    }

    // DJI flight-mode switch (C/N/S). Raw values match the packet encoding
    // (modeRaw & 0x03): Sport=0, Normal=1, Cinematic=2.
    public enum DjiFlightMode { Sport = 0, Normal = 1, Cinematic = 2 }

    // Current C/N/S switch position. Falls back to Normal when no RC is streaming
    // (e.g. keyboard play), which is the safe, neutral default.
    public static DjiFlightMode GetFlightMode()
    {
        if (instance != null && instance.currentFrameSnapshot.connected)
        {
            return (DjiFlightMode)instance.currentFrameSnapshot.flightMode;
        }
        return DjiFlightMode.Normal;
    }

    // Coarse connection phase for the overlay. Derived on the main thread from the
    // worker's published fields so the HUD can say *what* it's doing instead of just
    // "connected / not". The worker already walks these phases — it just never
    // surfaced them.
    private enum RcStatus { Disabled, Searching, Connecting, Connected, Reconnecting, NoController }

    private RcStatus GetStatus()
    {
        if (!directInputEnabled)
        {
            return RcStatus.Disabled;
        }

        // A packet arrived within the last 0.5s (Update keeps this fresh, so it
        // holds steady across the RC's ~9 Hz burst-close cadence).
        if (currentFrameSnapshot.connected)
        {
            return RcStatus.Connected;
        }

        bool haveIp = !string.IsNullOrEmpty(controllerIp);
        bool everStreamed = lastPacketTicksUtc != 0;  // got at least one packet this session

        if (!haveIp)
        {
            // No address yet: actively scanning the subnet, or idle if discovery is off.
            return autoDiscoverEnabled ? RcStatus.Searching : RcStatus.NoController;
        }

        // We have an address but no live stream right now.
        return everStreamed ? RcStatus.Reconnecting : RcStatus.Connecting;
    }

    private static string StatusPillText(RcStatus status)
    {
        switch (status)
        {
            case RcStatus.Connected:    return "CONNECTED";
            case RcStatus.Connecting:   return "CONNECTING";
            case RcStatus.Searching:    return "SEARCHING";
            case RcStatus.Reconnecting: return "RECONNECTING";
            case RcStatus.Disabled:     return "DISABLED";
            default:                    return "NO CONTROLLER";
        }
    }

    private string StatusDetailText(RcStatus status)
    {
        switch (status)
        {
            case RcStatus.Connected:    return string.IsNullOrEmpty(controllerIp) ? "streaming" : controllerIp;
            case RcStatus.Connecting:   return "connecting to " + controllerIp + "…";
            case RcStatus.Searching:
            {
                string probing = currentlyProbingIp;
                return string.IsNullOrEmpty(probing)
                    ? "scanning network…"
                    : "scanning " + probing + "…";
            }
            case RcStatus.Reconnecting: return "lost signal · retrying " + controllerIp + "…";
            case RcStatus.Disabled:     return "direct input off";
            default:                    return "set IP or enable auto-discovery";
        }
    }

    private Texture2D StatusPillTexture(RcStatus status)
    {
        switch (status)
        {
            case RcStatus.Connected:                          return overlayPillOnTex;
            case RcStatus.Connecting:
            case RcStatus.Searching:
            case RcStatus.Reconnecting:                       return overlayPillWaitTex;
            case RcStatus.Disabled:                           return overlayPillIdleTex;
            default:                                          return overlayPillOffTex;
        }
    }

    public static float GetAxisValue(string axisName)
    {
        if (instance != null && instance.currentFrameSnapshot.connected)
        {
            return instance.GetDirectAxis(axisName);
        }
        return Input.GetAxis(axisName);
    }

    public static bool GetButtonDownValue(string buttonName)
    {
        bool unityValue = Input.GetButtonDown(buttonName);
        if (instance == null || !instance.currentFrameSnapshot.connected)
        {
            return unityValue;
        }
        return instance.GetDirectButtonDown(buttonName) || unityValue;
    }

    public static bool GetButtonUpValue(string buttonName)
    {
        bool unityValue = Input.GetButtonUp(buttonName);
        if (instance == null || !instance.currentFrameSnapshot.connected)
        {
            return unityValue;
        }
        return instance.GetDirectButtonUp(buttonName) || unityValue;
    }

    public static void EnsureExists()
    {
        if (instance != null)
        {
            return;
        }

        GameObject go = new GameObject("DJI RC Input");
        instance = go.AddComponent<DjiRcInput>();
        DontDestroyOnLoad(go);
    }

    public void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void Start()
    {
        controllerIp = ResolveControllerIp();
        if (!directInputEnabled)
        {
            return;
        }

        if (string.IsNullOrEmpty(controllerIp))
        {
            if (autoDiscoverEnabled)
            {
                Debug.Log("DJI RC direct input: auto-discovery enabled.");
            }
            else
            {
                Debug.Log("DJI RC direct input disabled: set KESTREL_DJI_RC_IP or PlayerPrefs[djiRcIp], or enable auto-discovery.");
                return;
            }
        }

        workerThread = new Thread(WorkerLoop);
        workerThread.IsBackground = true;
        // Above-normal so the editor's render/physics/GC load on other threads can't
        // starve the RC reader and stall the effective input rate.
        workerThread.Priority = System.Threading.ThreadPriority.AboveNormal;
        workerThread.Start();
    }

    public void Update()
    {
        // Persist a freshly auto-discovered IP so the next Play connects straight to
        // it instead of re-scanning the subnet. PlayerPrefs is main-thread-only, so
        // the worker hands the value off here.
        string toPersist = ipPendingPersist;
        if (!string.IsNullOrEmpty(toPersist))
        {
            ipPendingPersist = null;
            if (PlayerPrefs.GetString(discoveredIpPrefsKey, "") != toPersist)
            {
                PlayerPrefs.SetString(discoveredIpPrefsKey, toPersist);
                PlayerPrefs.Save();
            }
        }

        lock (stateLock)
        {
            CopySnapshot(latestSnapshot, currentFrameSnapshot);
        }

        // The RC delivers data in ~9 Hz bursts and closes the socket between them,
        // so the raw socket state flaps every reconnect. Treat input as "connected"
        // as long as a packet arrived recently — this holds the last stick values
        // between bursts instead of zeroing them on every frame the socket is down.
        long ticksSinceData = DateTime.UtcNow.Ticks - lastPacketTicksUtc;
        currentFrameSnapshot.connected =
            lastPacketTicksUtc != 0 && ticksSinceData < (long)(0.5 * TimeSpan.TicksPerSecond);

        previousCameraSwitch = currentCameraSwitch;
        previousRestart = currentRestart;
        previousScore = currentScore;

        currentCameraSwitch = currentFrameSnapshot.cameraSwitch;
        currentRestart = currentFrameSnapshot.restart;
        currentScore = currentFrameSnapshot.score;

        // Low-volume effective-rate readout (every 2s) for diagnostics.
        long rateNow = DateTime.UtcNow.Ticks;
        if (lastRateTicks == 0)
        {
            lastRateTicks = rateNow;
            lastRatePackets = parsedRcPackets;
        }
        else if (rateNow - lastRateTicks >= 2 * TimeSpan.TicksPerSecond)
        {
            float seconds = (float)(rateNow - lastRateTicks) / TimeSpan.TicksPerSecond;
            lastMeasuredHz = (parsedRcPackets - lastRatePackets) / seconds;
            Debug.Log("DJI RC rate: " + lastMeasuredHz.ToString("0.0") + " Hz (rcPackets="
                + parsedRcPackets + ", conns=" + successfulConnections + ")");
            lastRateTicks = rateNow;
            lastRatePackets = parsedRcPackets;
        }
    }

    public void OnDestroy()
    {
        stopRequested = true;
        // Close whatever socket the worker is blocked on so a connect/receive/probe
        // call returns immediately. Without this, a worker mid subnet-scan outlives
        // the Join() timeout, keeps running into edit mode, and connects to the RC
        // after Stop — the "controller connects the moment I stop the game" symptom.
        try { activeSocket?.Close(); } catch { }
        try { activeProbeClient?.Close(); } catch { }
        if (workerThread != null && workerThread.IsAlive)
        {
            workerThread.Join(1500);
        }
        if (instance == this)
        {
            instance = null;
        }
    }

    public void OnGUI()
    {
        if (!showDebugOverlay)
        {
            return;
        }

        EnsureOverlayStyles();

        RcStatus status = GetStatus();
        bool connected = status == RcStatus.Connected;

        // ---- Layout metrics ----
        const float pad = 18f;
        const float panelW = 340f;
        const float headerH = 28f;
        const float detailH = 17f;
        const float hzH = 46f;
        const float axisRowH = 22f;
        const float axisGap = 10f;
        const float rowLabelW = 78f;
        const float rowValueW = 52f;
        int axisCount = 6;
        float bodyH = headerH + detailH + 12f + hzH + 16f + axisCount * axisRowH + (axisCount - 1) * axisGap;
        float panelH = pad + bodyH + pad;

        Rect panel = new Rect(overlayAnchor.x, overlayAnchor.y, panelW, panelH);

        // ---- Panel + border ----
        GUI.DrawTexture(panel, overlayPanelTex);
        DrawBorder(panel, overlayBorderTex);

        float left = panel.x + pad;
        float contentW = panelW - pad * 2f;
        float y = panel.y + pad;

        // ---- Header: title + connection-status pill ----
        GUI.Label(new Rect(left, y, contentW, headerH), "DJI RC", overlayTitleStyle);

        string pillText = StatusPillText(status);
        Vector2 pillSize = overlayPillStyle.CalcSize(new GUIContent(pillText));
        float pillW = pillSize.x + 18f;
        float pillH = 22f;
        Rect pill = new Rect(panel.xMax - pad - pillW, y + (headerH - pillH) / 2f, pillW, pillH);
        GUI.DrawTexture(pill, StatusPillTexture(status));
        GUI.Label(pill, pillText, overlayPillStyle);

        y += headerH;

        // ---- Status detail line (what the connection is actually doing) ----
        GUI.Label(new Rect(left, y, contentW, detailH), StatusDetailText(status), overlayDetailStyle);

        y += detailH + 12f;

        // ---- Refresh rate (the headline number) ----
        string hzText = connected ? lastMeasuredHz.ToString("0.0") : "--";
        GUI.Label(new Rect(left, y, contentW, hzH), hzText, overlayHzStyle);
        Vector2 hzSize = overlayHzStyle.CalcSize(new GUIContent(hzText));
        GUI.Label(new Rect(left + hzSize.x + 10f, y, 120f, hzH), "Hz", overlayUnitStyle);

        y += hzH + 16f;

        // ---- Axes ----
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Throttle", currentFrameSnapshot.throttle, connected);
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Rudder", currentFrameSnapshot.rudder, connected);
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Aileron", currentFrameSnapshot.aileron, connected);
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Elevator", currentFrameSnapshot.elevator, connected);
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Gimbal", currentFrameSnapshot.gimbalTilt, connected);
        DrawAxisRow(ref y, left, contentW, rowLabelW, rowValueW, axisRowH, axisGap, "Zoom", currentFrameSnapshot.zoom, connected);
    }

    private void DrawAxisRow(ref float y, float left, float contentW, float labelW, float valueW, float rowH, float gap, string label, float value, bool connected)
    {
        GUI.Label(new Rect(left, y, labelW, rowH), label, overlayAxisLabelStyle);

        float barX = left + labelW;
        float barW = contentW - labelW - valueW - 10f;
        float barH = 6f;
        Rect bar = new Rect(barX, y + (rowH - barH) / 2f, barW, barH);
        DrawBipolarBar(bar, connected ? value : 0f);

        string text = connected ? value.ToString("+0.00;-0.00; 0.00") : "--";
        GUI.Label(new Rect(left + contentW - valueW, y, valueW, rowH), text, overlayAxisValueStyle);

        y += rowH + gap;
    }

    private void DrawBipolarBar(Rect r, float value)
    {
        GUI.DrawTexture(r, overlayBarTrackTex);
        float mid = r.x + r.width / 2f;
        value = Mathf.Clamp(value, -1f, 1f);
        float w = Mathf.Abs(value) * (r.width / 2f);
        if (w > 0.5f)
        {
            Rect fill = value >= 0f
                ? new Rect(mid, r.y, w, r.height)
                : new Rect(mid - w, r.y, w, r.height);
            GUI.DrawTexture(fill, overlayBarFillTex);
        }
        // center tick
        GUI.DrawTexture(new Rect(mid - 0.5f, r.y - 1f, 1f, r.height + 2f), overlayBorderTex);
    }

    private static void DrawBorder(Rect r, Texture2D tex)
    {
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), tex);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), tex);
        GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), tex);
        GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), tex);
    }

    private static Texture2D SolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    private void EnsureOverlayStyles()
    {
        if (overlayStylesReady)
        {
            return;
        }

        overlayPanelTex = SolidTexture(new Color(0.07f, 0.08f, 0.10f, 0.92f));
        overlayBorderTex = SolidTexture(new Color(1f, 1f, 1f, 0.14f));
        overlayBarTrackTex = SolidTexture(new Color(1f, 1f, 1f, 0.10f));
        overlayBarFillTex = SolidTexture(new Color(0.36f, 0.74f, 1f, 0.95f));
        overlayPillOnTex = SolidTexture(new Color(0.20f, 0.70f, 0.40f, 0.95f));
        overlayPillOffTex = SolidTexture(new Color(0.78f, 0.28f, 0.30f, 0.95f));
        overlayPillWaitTex = SolidTexture(new Color(0.85f, 0.62f, 0.18f, 0.95f));   // searching/connecting/reconnecting
        overlayPillIdleTex = SolidTexture(new Color(0.34f, 0.37f, 0.42f, 0.95f));   // disabled

        Color textBright = new Color(0.95f, 0.96f, 0.98f);
        Color textDim = new Color(0.62f, 0.66f, 0.72f);

        overlayTitleStyle = new GUIStyle
        {
            fontSize = 19,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        overlayTitleStyle.normal.textColor = textBright;

        overlayPillStyle = new GUIStyle
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        overlayPillStyle.normal.textColor = Color.white;

        overlayDetailStyle = new GUIStyle
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft
        };
        overlayDetailStyle.normal.textColor = textDim;

        overlayHzStyle = new GUIStyle
        {
            fontSize = 34,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerLeft
        };
        overlayHzStyle.normal.textColor = textBright;

        overlayUnitStyle = new GUIStyle
        {
            fontSize = 12,
            alignment = TextAnchor.LowerLeft
        };
        overlayUnitStyle.normal.textColor = textDim;

        overlayAxisLabelStyle = new GUIStyle
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleLeft
        };
        overlayAxisLabelStyle.normal.textColor = textBright;

        overlayAxisValueStyle = new GUIStyle
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        overlayAxisValueStyle.normal.textColor = textDim;

        overlayStylesReady = true;
    }

    private string ResolveControllerIp()
    {
        if (!string.IsNullOrEmpty(controllerIp))
        {
            return controllerIp;
        }

        string envIp = Environment.GetEnvironmentVariable("KESTREL_DJI_RC_IP");
        if (!string.IsNullOrEmpty(envIp))
        {
            return envIp;
        }

        if (PlayerPrefs.HasKey(playerPrefsIpKey))
        {
            return PlayerPrefs.GetString(playerPrefsIpKey);
        }

        // Previously auto-discovered IP. Mark it as "discovered" so that if the RC's
        // DHCP lease has moved and this address is now stale, the connect-failure
        // fallback in the worker loop will clear it and re-scan instead of retrying
        // a dead address forever.
        if (PlayerPrefs.HasKey(discoveredIpPrefsKey))
        {
            string cached = PlayerPrefs.GetString(discoveredIpPrefsKey);
            if (!string.IsNullOrEmpty(cached))
            {
                controllerIpWasDiscovered = true;
                return cached;
            }
        }

        return "";
    }

    private float GetDirectAxis(string axisName)
    {
        switch (axisName)
        {
            case "Throttle":
                return currentFrameSnapshot.throttle;
            case "Rudder":
                return currentFrameSnapshot.rudder;
            case "Aileron":
                return currentFrameSnapshot.aileron;
            case "Elevator":
                return currentFrameSnapshot.elevator;
            case "GimbalTilt":
                return currentFrameSnapshot.gimbalTilt;
            case "Zoom":
                return currentFrameSnapshot.zoom;
            default:
                return Input.GetAxis(axisName);
        }
    }

    private bool GetDirectButtonDown(string buttonName)
    {
        switch (buttonName)
        {
            case "CameraSwitch":
                return currentCameraSwitch && !previousCameraSwitch;
            case "Restart":
                return currentRestart && !previousRestart;
            case "Score":
                return currentScore && !previousScore;
            default:
                return false;
        }
    }

    private bool GetDirectButtonUp(string buttonName)
    {
        switch (buttonName)
        {
            case "CameraSwitch":
                return !currentCameraSwitch && previousCameraSwitch;
            case "Restart":
                return !currentRestart && previousRestart;
            case "Score":
                return !currentScore && previousScore;
            default:
                return false;
        }
    }

    private void WorkerLoop()
    {
        while (!stopRequested)
        {
            if (string.IsNullOrEmpty(controllerIp))
            {
                if (!autoDiscoverEnabled)
                {
                    Thread.Sleep((int)(reconnectDelaySeconds * 1000.0f));
                    continue;
                }

                long nowTicks = DateTime.UtcNow.Ticks;
                if (nowTicks < nextDiscoveryTicksUtc)
                {
                    Thread.Sleep(250);
                    continue;
                }

                string discoveredIp;
                bool foundController = DiscoverControllerIp(out discoveredIp);
                if (!foundController || string.IsNullOrEmpty(discoveredIp))
                {
                    nextDiscoveryTicksUtc = nowTicks + (long)(discoveryRetryDelaySeconds * TimeSpan.TicksPerSecond);
                    Debug.Log("DJI RC auto-discovery: no controller found, retrying.");
                    Thread.Sleep(250);
                    continue;
                }

                controllerIp = discoveredIp;
                controllerIpWasDiscovered = true;
                nextDiscoveryTicksUtc = 0;
                lastDiscoveredIp = controllerIp;
                ipPendingPersist = controllerIp;  // cache it (main thread writes PlayerPrefs)
                Debug.Log("DJI RC auto-discovery found controller at " + controllerIp);
            }

            Socket socket = null;
            bool connectedThisAttempt = false;
            int packetsAtConnect = 0;
            try
            {
                connectionAttempts++;
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                activeSocket = socket;
                socket.NoDelay = true;
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                // NO ReceiveTimeout/SendTimeout: the socket stays NON-BLOCKING for its
                // whole life (see below — we never restore blocking), and on a
                // non-blocking socket a slow op returns WouldBlock instead of stalling,
                // so a 50ms abort timeout is both moot and dangerous. The earlier 50ms
                // SendTimeout on a *blocking* keepalive Send was the cause of the
                // "9Hz with zero reconnects, then 4Hz with reconnects" flapping: a WiFi
                // jitter spike (measured ~169ms on this link) stalled Send past 50ms,
                // threw TimedOut, and tore down a perfectly healthy connection. The C
                // reference (dji_rc_joystick.c) keeps the fd non-blocking and has no
                // such timeout — a slow link just makes poll() wait, never a teardown.
                // Non-blocking connect + Poll, mirroring dji-rc-joystick.c exactly.
                // The RC closes the socket after every ~9Hz burst, so we reconnect
                // several times a SECOND — reconnect latency is the dominant cost.
                // BeginConnect/WaitOne routes every connect through the .NET/Mono
                // ThreadPool; under this churn the threadpool handoff adds tens-to-
                // hundreds of ms per connect (and starves under load), which is what
                // pinned the effective rate at ~2Hz for long stretches. A direct
                // non-blocking connect has no threadpool dependency and matches the
                // C reference's sub-millisecond LAN reconnect.
                socket.Blocking = false;
                try
                {
                    socket.Connect(controllerIp, controllerPort);
                }
                catch (SocketException ex)
                    when (ex.SocketErrorCode == SocketError.WouldBlock ||
                          ex.SocketErrorCode == SocketError.InProgress)
                {
                    // Expected: connection is in progress on a non-blocking socket.
                }
                // Wait for the socket to become writable (connected) or fail.
                if (!socket.Poll(connectTimeoutMs * 1000, SelectMode.SelectWrite))
                {
                    try { socket.Close(); } catch { }
                    throw new SocketException((int)SocketError.TimedOut);
                }
                int soError = (int)socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
                if (soError != 0)
                {
                    try { socket.Close(); } catch { }
                    throw new SocketException(soError);
                }
                // Keep the socket NON-BLOCKING for the receive loop (do NOT restore
                // blocking). Reads are Poll-gated and the keepalive Send tolerates
                // WouldBlock, so transient WiFi stalls no longer abort the connection.
                connectedThisAttempt = true;
                consecutiveConnectFailures = 0;
                successfulConnections++;
                lastDisconnectReason = "";
                // The RC closes after every burst, so we reconnect ~9x/sec. Log only
                // on the transition into streaming — never per burst (spam + thread
                // overhead that throttles the achievable rate).
                if (!streamingActive)
                {
                    streamingActive = true;
                    Debug.Log("Connected to DJI RC at " + controllerIp + ":" + controllerPort);
                }

                lock (stateLock)
                {
                    latestSnapshot.connected = true;
                }

                packetsAtConnect = parsedRcPackets;
                RunConnectedLoop(socket);
            }
            catch (Exception ex)
            {
                lastDisconnectReason = ex.Message;
                if (!connectedThisAttempt)
                {
                    consecutiveConnectFailures++;
                }
                // Routine burst-close ("Connection reset by peer") is expected and
                // silent; genuine loss is reported below when we fall back to rescan.
            }
            finally
            {
                activeSocket = null;
                if (socket != null)
                {
                    try
                    {
                        socket.Close();
                    }
                    catch
                    {
                    }
                }

                lock (stateLock)
                {
                    latestSnapshot.connected = false;
                }

                // Keep a discovered IP and reconnect to it directly after a drop —
                // mid-stream resets from the RC are common and the address is still
                // valid. Only fall back to a full subnet re-discovery once the
                // initial Connect() keeps failing, which means the IP went stale.
                // A known-good RC IP is stable for the session; only fall back to a
                // slow subnet rescan after many consecutive connect failures so a
                // brief refusal streak doesn't cause a multi-second discovery stall.
                if (controllerIpWasDiscovered && consecutiveConnectFailures >= 40)
                {
                    controllerIp = "";
                    controllerIpWasDiscovered = false;
                    consecutiveConnectFailures = 0;
                    if (streamingActive)
                    {
                        streamingActive = false;
                        Debug.Log("DJI RC stream lost, rediscovering. Last reason: " + lastDisconnectReason);
                    }
                }
            }

            if (!stopRequested)
            {
                // The RC closes the socket after each data burst, so a clean
                // burst-close is NORMAL: reconnect immediately to sustain ~9 Hz.
                // Only back off when we have no IP (about to rescan) or the
                // Connect() itself is failing (address likely stale/unreachable).
                int retryMs;
                if (string.IsNullOrEmpty(controllerIp))
                    retryMs = (int)(reconnectDelaySeconds * 1000.0f);
                else if (connectedThisAttempt)
                {
                    if (parsedRcPackets > packetsAtConnect)
                    {
                        // Healthy connection that delivered data: reconnect now to
                        // catch the next burst, and clear any storm backoff.
                        consecutiveEmptyConnections = 0;
                        retryMs = 0;
                    }
                    else
                    {
                        // Accepted but delivered NO packet. A few of these are normal
                        // (startup, an occasional empty burst) so stay responsive. But
                        // a sustained run means another client holds the RC's single
                        // data slot and it's accept-then-FIN-closing us; hammering at
                        // 15 ms then spins a ~30x/sec storm that pins the rate at
                        // 1-3 Hz (and worsens the contention). Ramp the backoff so we
                        // yield the slot — once it frees, a single client reclaims the
                        // full ~9 Hz. The counter resets the instant a packet arrives,
                        // so the healthy path (connections deliver many packets) never
                        // engages this.
                        consecutiveEmptyConnections++;
                        retryMs = consecutiveEmptyConnections < 8
                            ? 15
                            : Math.Min(250, 15 * consecutiveEmptyConnections);
                    }
                }
                else
                    retryMs = 100;          // connect failed — brief backoff
                if (retryMs > 0)
                {
                    Thread.Sleep(retryMs);
                }
            }
        }
    }

    private bool DiscoverControllerIp(out string discoveredIp)
    {
        discoveredIp = "";
        List<string> candidates = BuildDiscoveryCandidates();
        if (candidates.Count == 0)
        {
            return false;
        }

        int openCandidateCount = 0;
        string soleOpenCandidate = "";

        for (int i = 0; i < candidates.Count && !stopRequested; i++)
        {
            currentlyProbingIp = candidates[i];
            bool portOpen;
            if (ProbeControllerHost(candidates[i], out portOpen))
            {
                discoveredIp = candidates[i];
                return true;
            }

            if (portOpen)
            {
                openCandidateCount++;
                soleOpenCandidate = candidates[i];
            }
        }

        currentlyProbingIp = "";

        if (openCandidateCount == 1)
        {
            discoveredIp = soleOpenCandidate;
            return true;
        }

        return false;
    }

    private List<string> BuildDiscoveryCandidates()
    {
        List<string> candidates = new List<string>();
        HashSet<string> seen = new HashSet<string>();
        NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();

        foreach (NetworkInterface networkInterface in interfaces)
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            IPInterfaceProperties properties = networkInterface.GetIPProperties();
            foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null)
                {
                    continue;
                }

                AddSubnetCandidates(unicast.Address, unicast.IPv4Mask, candidates, seen);
            }
        }

        return candidates;
    }

    private void AddSubnetCandidates(IPAddress address, IPAddress subnetMask, List<string> candidates, HashSet<string> seen)
    {
        uint ip = IPv4ToUInt32(address);
        uint mask = IPv4ToUInt32(subnetMask);
        uint networkBase = ip & mask;
        uint hostMask = ~mask;
        if (hostMask <= 1)
        {
            return;
        }

        int maxHost = (int)Math.Min(hostMask - 1, 1022u);
        if (maxHost < 1)
        {
            return;
        }

        int selfHost = (int)(ip - networkBase);
        AddHostRange(networkBase, selfHost, 2, Math.Min(40, maxHost), candidates, seen);
        AddHostRange(networkBase, selfHost, 1, maxHost, candidates, seen);
    }

    private void AddHostRange(uint networkBase, int selfHost, int startHost, int endHost, List<string> candidates, HashSet<string> seen)
    {
        for (int host = startHost; host <= endHost; host++)
        {
            if (host == selfHost)
            {
                continue;
            }

            string candidate = UInt32ToIPv4String(networkBase + (uint)host);
            if (seen.Add(candidate))
            {
                candidates.Add(candidate);
            }
        }
    }

    private bool ProbeControllerHost(string ip, out bool portOpen)
    {
        portOpen = false;
        TcpClient client = null;

        try
        {
            client = new TcpClient();
            activeProbeClient = client;
            IAsyncResult asyncResult = client.BeginConnect(ip, controllerPort, null, null);
            if (!asyncResult.AsyncWaitHandle.WaitOne(discoveryConnectTimeoutMs))
            {
                return false;
            }

            client.EndConnect(asyncResult);
            client.NoDelay = true;
            client.ReceiveTimeout = discoveryProbeTimeoutMs;
            client.SendTimeout = discoveryProbeTimeoutMs;
            portOpen = true;

            NetworkStream stream = client.GetStream();
            byte[] keepalive = BuildKeepalive(1);
            stream.Write(keepalive, 0, keepalive.Length);

            byte[] probeBuffer = new byte[256];
            for (int attempt = 0; attempt < discoveryProbeAttempts && !stopRequested; attempt++)
            {
                int bytesRead = stream.Read(probeBuffer, 0, probeBuffer.Length);
                if (bytesRead >= 8 &&
                    probeBuffer[0] == TcpMagic[0] &&
                    probeBuffer[1] == TcpMagic[1] &&
                    probeBuffer[2] == TcpMagic[2] &&
                    probeBuffer[3] == TcpMagic[3])
                {
                    return true;
                }
            }
        }
        catch
        {
        }
        finally
        {
            activeProbeClient = null;
            if (client != null)
            {
                client.Close();
            }
        }

        return false;
    }

    private void RunConnectedLoop(Socket socket)
    {
        // Send the first keepalive immediately: the RC stays silent (and closes the
        // socket in ~13ms) until prompted, so any delay here costs the whole burst.
        long nextKeepaliveTicks = 0;
        streamBuffer.Clear();

        // Silence watchdog: the RC can leave a socket half-open and go silent for
        // seconds (we keepalive into the void with no FIN to break us out), which
        // shows up as a long 0 Hz stall. If no packet arrives within this window,
        // tear the connection down and reconnect to recover fast.
        const long silenceTimeoutTicks = (long)(0.75 * TimeSpan.TicksPerSecond);
        long loopStartTicks = DateTime.UtcNow.Ticks;
        long lastSeenPacketTicks = lastPacketTicksUtc;

        while (!stopRequested && socket.Connected)
        {
            long nowTicks = DateTime.UtcNow.Ticks;

            if (lastPacketTicksUtc != lastSeenPacketTicks)
            {
                lastSeenPacketTicks = lastPacketTicksUtc;
            }
            else if (nowTicks - loopStartTicks > silenceTimeoutTicks &&
                     nowTicks - lastSeenPacketTicks > silenceTimeoutTicks)
            {
                break;  // RC went silent on a live socket — recycle the connection.
            }

            if (nowTicks >= nextKeepaliveTicks)
            {
                byte[] keepalive = BuildKeepalive(keepaliveSequence++);
                try
                {
                    socket.Send(keepalive);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
                {
                    // Send buffer momentarily full (WiFi stall). The keepalive is tiny
                    // and re-sent on the next tick, so skip it rather than tearing the
                    // connection down — a genuinely dead link is caught by the silence
                    // watchdog above. This is the non-blocking analogue of the C
                    // reference tolerating EAGAIN on send.
                }
                nextKeepaliveTicks = nowTicks + (long)(keepaliveIntervalSeconds * TimeSpan.TicksPerSecond);
            }

            if (!socket.Poll(20000, SelectMode.SelectRead))
            {
                continue;
            }

            int bytesRead;
            try
            {
                bytesRead = socket.Receive(readBuffer);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
            {
                // Poll reported readable but the read raced (spurious wakeup / data
                // already drained). No data ≠ disconnect on a non-blocking socket —
                // loop and poll again instead of reconnecting.
                continue;
            }
            if (bytesRead <= 0)
            {
                break;
            }

            // Keepalives fire on a fixed cadence (see nextKeepaliveTicks above),
            // exactly like dji-rc-joystick.c. Do NOT defer them on receive — that
            // perpetually postpones the keepalive while data flows and starves the
            // stream down to ~1-2 Hz.

            for (int i = 0; i < bytesRead; i++)
            {
                streamBuffer.Add(readBuffer[i]);
            }
            ConsumeFrames();
        }
    }

    private void ConsumeFrames()
    {
        int offset = 0;
        int lastFrameEnd = 0;

        while (offset + 8 <= streamBuffer.Count)
        {
            if (!HasMagicAt(offset))
            {
                offset++;
                continue;
            }

            int payloadLength = ReadInt32LE(streamBuffer, offset + 4);
            int frameEnd = offset + 8 + payloadLength;
            if (payloadLength < 0 || frameEnd > streamBuffer.Count)
            {
                break;
            }

            tcpFramesSeen++;
            ParseDumlPacket(offset + 8, payloadLength);
            lastFrameEnd = frameEnd;
            offset = frameEnd;
        }

        if (lastFrameEnd > 0)
        {
            streamBuffer.RemoveRange(0, lastFrameEnd);
        }
        else if (streamBuffer.Count > 65536)
        {
            streamBuffer.RemoveRange(0, streamBuffer.Count - 8192);
        }
    }

    private bool HasMagicAt(int offset)
    {
        return streamBuffer[offset] == TcpMagic[0]
            && streamBuffer[offset + 1] == TcpMagic[1]
            && streamBuffer[offset + 2] == TcpMagic[2]
            && streamBuffer[offset + 3] == TcpMagic[3];
    }

    private void ParseDumlPacket(int offset, int length)
    {
        if (length < 13 || streamBuffer[offset] != 0x55)
        {
            return;
        }

        byte cmdSet = streamBuffer[offset + 9];
        byte cmdId = streamBuffer[offset + 10];
        if (cmdSet != 0x06 || cmdId != 0xAE)
        {
            return;
        }

        int payloadLength = length - 13;
        if (payloadLength < 17)
        {
            return;
        }

        if (payloadLength > payloadScratch.Length)
        {
            return;
        }

        byte[] payload = payloadScratch;
        for (int i = 0; i < payloadLength; i++)
        {
            payload[i] = streamBuffer[offset + 11 + i];
        }

        ushort buttons = ReadUInt16LE(payload, 0);
        ushort modeRaw = ReadUInt16LE(payload, 2);

        InputSnapshot snapshot = parseSnapshot;
        snapshot.connected = true;
        snapshot.rudder = DecodeAxis(ChLh, payload, payloadLength);
        snapshot.throttle = DecodeAxis(ChLv, payload, payloadLength);
        snapshot.aileron = DecodeAxis(ChRh, payload, payloadLength);
        snapshot.elevator = DecodeAxis(ChRv, payload, payloadLength);
        // C/N/S flight-mode switch lives in the low 2 bits of Ch[1] (modeRaw):
        // 0=Sport, 1=Normal, 2=Cinematic. The C1/C2 back buttons sit in bits 2-3.
        snapshot.flightMode = modeRaw & 0x03;
        // Ch7 (right back wheel) drives the gimbal-camera zoom; Ch6 (left back wheel)
        // drives the gimbal tilt.
        snapshot.gimbalTilt = DecodeAxis(ChLw, payload, payloadLength);
        snapshot.zoom = DecodeAxis(ChRw, payload, payloadLength);
        snapshot.cameraSwitch = (modeRaw & BtnC1Mask) != 0;
        snapshot.restart = (modeRaw & BtnC2Mask) != 0 || (buttons & BtnCamFullMask) != 0;
        snapshot.score = (buttons & BtnRthMask) != 0 || (buttons & BtnRecMask) != 0;
        parsedRcPackets++;
        lastPacketTicksUtc = DateTime.UtcNow.Ticks;

        lock (stateLock)
        {
            CopySnapshot(snapshot, latestSnapshot);
        }
    }

    private static float DecodeAxis(int channelIndex, byte[] payload, int payloadLength)
    {
        int positionIndex = 2 * channelIndex + 1;
        int wrapIndex = 2 * channelIndex + 2;
        if (wrapIndex >= payloadLength)
        {
            return 0.0f;
        }

        int position = payload[positionIndex];
        int wrapCount = payload[wrapIndex];
        int value = (wrapCount - WrapCenter) * 256 + position;
        return Mathf.Clamp(value / AxisRange, -1.0f, 1.0f);
    }

    private static void CopySnapshot(InputSnapshot source, InputSnapshot destination)
    {
        destination.connected = source.connected;
        destination.throttle = source.throttle;
        destination.rudder = source.rudder;
        destination.aileron = source.aileron;
        destination.elevator = source.elevator;
        destination.flightMode = source.flightMode;
        destination.gimbalTilt = source.gimbalTilt;
        destination.zoom = source.zoom;
        destination.cameraSwitch = source.cameraSwitch;
        destination.restart = source.restart;
        destination.score = source.score;
    }

    private static int ReadInt32LE(List<byte> buffer, int offset)
    {
        return buffer[offset]
            | (buffer[offset + 1] << 8)
            | (buffer[offset + 2] << 16)
            | (buffer[offset + 3] << 24);
    }

    private static ushort ReadUInt16LE(byte[] buffer, int offset)
    {
        return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
    }

    private static uint IPv4ToUInt32(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24)
            | ((uint)bytes[1] << 16)
            | ((uint)bytes[2] << 8)
            | bytes[3];
    }

    private static string UInt32ToIPv4String(uint value)
    {
        byte[] bytes = new byte[4];
        bytes[0] = (byte)((value >> 24) & 0xFF);
        bytes[1] = (byte)((value >> 16) & 0xFF);
        bytes[2] = (byte)((value >> 8) & 0xFF);
        bytes[3] = (byte)(value & 0xFF);
        return new IPAddress(bytes).ToString();
    }

    private static byte[] BuildKeepalive(ushort sequence)
    {
        byte[] packet = new byte[13];
        packet[0] = 0x55;
        packet[1] = 13;
        packet[2] = 0x04;
        packet[3] = ComputeCrc8(packet, 3);
        packet[4] = 2;
        packet[5] = 6;
        packet[6] = (byte)(sequence & 0xFF);
        packet[7] = (byte)((sequence >> 8) & 0xFF);
        packet[8] = 0;
        packet[9] = 0x00;
        packet[10] = 0x01;

        ushort crc = ComputeCrc16(packet, 11);
        packet[11] = (byte)(crc & 0xFF);
        packet[12] = (byte)((crc >> 8) & 0xFF);

        byte[] frame = new byte[21];
        frame[0] = TcpMagic[0];
        frame[1] = TcpMagic[1];
        frame[2] = TcpMagic[2];
        frame[3] = TcpMagic[3];
        frame[4] = 13;
        frame[5] = 0;
        frame[6] = 0;
        frame[7] = 0;
        Buffer.BlockCopy(packet, 0, frame, 8, packet.Length);
        return frame;
    }

    private static byte ComputeCrc8(byte[] data, int length)
    {
        byte crc = 0x77;
        for (int i = 0; i < length; i++)
        {
            crc = Crc8Tab[(crc ^ data[i]) & 0xFF];
        }
        return crc;
    }

    private static ushort ComputeCrc16(byte[] data, int length)
    {
        ushort crc = 0x3692;
        for (int i = 0; i < length; i++)
        {
            crc = (ushort)((crc >> 8) ^ Crc16Tab[(crc ^ data[i]) & 0xFF]);
        }
        return crc;
    }
}
