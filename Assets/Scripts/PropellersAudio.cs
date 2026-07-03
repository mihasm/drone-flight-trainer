using System;
using UnityEngine;

public class PropellersAudio : MonoBehaviour
{
    [Serializable]
    public class AdvancedSetttings // A class for storing the advanced options.
    {
        public float engineMinDistance = 50f;                   // The min distance of the engine audio source.
        public float engineMaxDistance = 1000f;                 // The max distance of the engine audio source.
        public float engineDopplerLevel = 1f;                   // The doppler level of the engine audio source.
        [Range(0f, 1f)] public float engineMasterVolume = 0.5f; // An overall control of the engine sound volume.
        public float windMinDistance = 10f;                     // The min distance of the wind audio source.
        public float windMaxDistance = 100f;                    // The max distance of the wind audio source.
        public float windDopplerLevel = 1f;                     // The doppler level of the wind audio source.
        [Range(0f, 1f)] public float windMasterVolume = 0.5f;   // An overall control of the wind sound volume.
    }

    [SerializeField] private AudioClip m_EngineSound;                     // Looped engine sound, whose pitch and volume are affected by the plane's throttle setting.
    [SerializeField] private float m_EngineMinThrottlePitch = 0.4f;       // Pitch of the engine sound when at minimum throttle.
    [SerializeField] private float m_EngineMaxThrottlePitch = 2f;         // Pitch of the engine sound when at maximum throttle.
    [SerializeField] private float m_EngineFwdSpeedMultiplier = 0.002f;   // Additional multiplier for an increase in pitch of the engine from the plane's speed.
    [SerializeField] private AudioClip m_WindSound;                       // Looped wind sound, whose pitch and volume are affected by the plane's velocity.
    [SerializeField] private float m_WindBasePitch = 0.2f;                // starting pitch for wind (when plane is at zero speed)
    [SerializeField] private float m_WindSpeedPitchFactor = 0.004f;       // Relative increase in pitch of the wind from the plane's speed.
    [SerializeField] private float m_WindMaxSpeedVolume = 100;            // the speed the aircraft much reach before the wind sound reaches maximum volume.
    [SerializeField] private float m_RotorSpreadInfluence = 1.2f;         // how strongly rotor differential (braking/turning effort) adds to the sound.
    [SerializeField] private float m_EngineResponseTime = 0.05f;          // smoothing time constant (s) for the engine load — small so spool-ups stay snappy.
    [SerializeField] private float m_PropellerDetune = 0.03f;             // fixed per-rotor pitch spread so the four voices never align perfectly (chorus/beating, like a real quad).
    [SerializeField] private float m_PropellerRpmPitchSpread = 0.5f;      // how much each rotor's own RPM (vs the mean) pushes that voice's pitch — makes the faster rotor in a turn audibly higher.
    [SerializeField] private float m_PerVoiceVolume = 0.4f;               // volume of each of the four engine voices (they sum, so this is < 1 to keep overall loudness sane).
    [SerializeField] private AdvancedSetttings m_AdvancedSetttings = new AdvancedSetttings();// container to make advanced settings appear as rollout in inspector

    private const int kRotorCount = 4;
    private AudioSource[] m_EngineSoundSources;  // One engine voice per rotor, each slightly detuned and driven by its own RPM.
    private float[] m_RotorDetune;               // Fixed per-rotor pitch multiplier (computed from m_PropellerDetune).
    private AudioSource m_WindSoundSource;    // Reference to the AudioSource for the wind.
    private PropellersController m_Propellers;      // Reference to the aeroplane controller.
    private Rigidbody m_Rigidbody;
    private float m_SmoothedLoad;             // low-pass-filtered rotor load driving engine pitch/volume.


    private void Awake()
    {
        // Set up the reference to the aeroplane controller.
		m_Propellers = GetComponent<PropellersController>();
        m_Rigidbody = GetComponent<Rigidbody>();


        // One engine voice per rotor. Each gets a fixed pitch offset so they never sit
        // perfectly in tune (real quad motors are never identical), and in Update each
        // tracks its own rotor's RPM — so the faster rotor in a turn sounds higher.
        m_EngineSoundSources = new AudioSource[kRotorCount];
        m_RotorDetune = new float[kRotorCount];
        // Irregular offset pattern (spans -1..1) so the four voices don't beat at one clean rate.
        float[] detunePattern = { -1f, 0.33f, -0.33f, 1f };
        for (int i = 0; i < kRotorCount; i++)
        {
            m_RotorDetune[i] = 1f + 0.5f * m_PropellerDetune * detunePattern[i];

            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.clip = m_EngineSound;
            src.loop = true;
            src.dopplerLevel = m_AdvancedSetttings.engineDopplerLevel;
            src.spatialBlend = 1;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 10;
            src.maxDistance = 500;
            m_EngineSoundSources[i] = src;
        }

        m_WindSoundSource = gameObject.AddComponent<AudioSource>();
        m_WindSoundSource.playOnAwake = false;

        // Assign clip to the wind audiosource.
        m_WindSoundSource.clip = m_WindSound;

        m_WindSoundSource.minDistance = m_AdvancedSetttings.windMinDistance;
        m_WindSoundSource.maxDistance = m_AdvancedSetttings.windMaxDistance;
        m_WindSoundSource.loop = true;
        m_WindSoundSource.dopplerLevel = m_AdvancedSetttings.windDopplerLevel;
		m_WindSoundSource.spatialBlend = 1;
		m_WindSoundSource.rolloffMode = AudioRolloffMode.Logarithmic;
		m_WindSoundSource.minDistance = 20;
		m_WindSoundSource.maxDistance = 1000;

        // call update here to set the sounds pitch and volumes before they actually play
        Update();

        // Start the sounds playing.
        for (int i = 0; i < kRotorCount; i++)
            m_EngineSoundSources[i].Play();
        m_WindSoundSource.Play();
    }


    private void Update()
    {
        // Rotor "load" drives the engine sound. It has two parts, both normalised to max
        // rotor speed:
        //   * mean RPM  — the collective component (hover/climb/altitude-hold thrust),
        //   * rotor spread — the differential the mixer commands to change attitude.
        // The spread is what makes the drone audibly spool up when STOPPING or turning:
        // braking pitches the nose back, which drives the four rotors apart, so the
        // sound swells even though the average barely changes. A plain sum-of-squares
        // power metric misses this because the spin-ups and spin-downs cancel.
        float maxRPM = Mathf.Max(1f, m_Propellers.getMaxRPM());
        // Collective term squared so it matches the old power-proportion baseline at
        // hover (no surprise change in resting pitch); spread term added linearly on top.
        float meanFrac = m_Propellers.getMeanRPM() / maxRPM;
        float collectiveLoad = meanFrac * meanFrac;
        float spreadLoad = m_Propellers.getRPMSpread() / maxRPM;
        float load = Mathf.Clamp01(collectiveLoad + m_RotorSpreadInfluence * spreadLoad);

        // Light low-pass so transients (a hard stop) stay punchy but we avoid zipper noise.
        float k = (m_EngineResponseTime > 0f) ? 1f - Mathf.Exp(-Time.deltaTime / m_EngineResponseTime) : 1f;
        m_SmoothedLoad = Mathf.Lerp(m_SmoothedLoad, load, k);

        // Engine pitch rises with rotor load, plus a small forward-speed term for the
        // dive whine. The load term dominates, so the spool-up on a stop is no longer
        // masked by the speed term dropping as the drone slows. This is the shared base
        // pitch; each rotor's voice then offsets it by its own RPM and a fixed detune.
        float basePitch = Mathf.Lerp(m_EngineMinThrottlePitch, m_EngineMaxThrottlePitch, m_SmoothedLoad)
                          + m_Rigidbody.linearVelocity.magnitude * m_EngineFwdSpeedMultiplier;

        // Engine volume: same shape as the original (engineMasterVolume is the load at
        // which volume saturates, so hover stays at its previous level), but now fed by
        // the rotor load, so braking/turns swell it toward full instead of holding flat.
        // Split across the four voices (they sum) via m_PerVoiceVolume.
        float voiceVolume = Mathf.Clamp01(m_SmoothedLoad / Mathf.Max(1e-4f, m_AdvancedSetttings.engineMasterVolume))
                            * m_PerVoiceVolume;

        float meanRPM = m_Propellers.getMeanRPM();
        for (int i = 0; i < kRotorCount; i++)
        {
            // Signed deviation of this rotor from the mean, as a fraction of full scale.
            // Positive = this rotor is spinning faster than its siblings -> pitched up.
            float dev = (Mathf.Abs(m_Propellers.getRPM(i)) - meanRPM) / maxRPM;
            m_EngineSoundSources[i].pitch = (basePitch + dev * m_PropellerRpmPitchSpread) * m_RotorDetune[i];
            m_EngineSoundSources[i].volume = voiceVolume;
        }

        // Set the wind's pitch and volume to be proportional to the aeroplane's forward speed.
        float planeSpeed = m_Rigidbody.linearVelocity.magnitude;
        m_WindSoundSource.pitch = m_WindBasePitch + planeSpeed*m_WindSpeedPitchFactor;
        m_WindSoundSource.volume = Mathf.InverseLerp(0, m_WindMaxSpeedVolume, planeSpeed)*m_AdvancedSetttings.windMasterVolume;
    }
}