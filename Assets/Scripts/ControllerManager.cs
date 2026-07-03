using UnityEngine;
using System.Collections;

public class ControllerManager : MonoBehaviour {
	public enum ControlMode{Stabilized, Manual};

	public ControlMode anglesControl;
	public float tiltAngle;
	public float rollSensitivity;
	public float pitchSensitivity;
	public float yawSensitivity;
	public float tiltAngleKp;
	public float yawAngleKp;
	public float tiltRateKp;
	public float yawRateKp;

	public ControlMode heightControl;
	public float verticalSpeedSensitivity;
	public float heightSensitivity;
	public float verticalSpeedKp;

	public bool squareMapping;
	public bool invertAxisT;
	public bool invertAxisR;
	public bool invertAxisE;
	public bool invertAxisA;


	private float rollRef;
	private float pitchRef;
	private float yawRef;
	private Vector3 angularRatesRef;
	private float verticalSpeedRef;
	private Rigidbody rb;
	private Vector3 acceleration;
	private float lastUserRudderInput;
	// Baseline RPM that exactly cancels gravity at hover. Solved from the prop thrust
	// model for m·g (0.4 kg · 9.81 = 3.924 N → 0.981 N/prop): the old 8200 produced only
	// ~3.91 N, a ~0.014 N deficit that made the drone sag. 8214.5 zeroes that out so the
	// height loop holds altitude instead of fighting a constant downward bias.
	private float heightFeedforward = 8214.5f;

	// --- Altitude hold (DJI baro/GPS behavior) ---
	// With centered throttle a real DJI parks at a fixed height. We capture the altitude
	// on stick release and command a vertical speed proportional to the error, so the
	// drone returns to (and holds) that height instead of slowly drifting.
	public float altitudeHoldKp = 1.0f;   // s^-1: altitude error (m) → vertical-speed command (m/s)
	private float altitudeHoldRef;
	private bool altitudeHoldActive;

	// ---- DJI Mini 3 flight-mode emulation (C/N/S switch) ----
	// One linear-damping value shared by all modes (the real airframe's drag is
	// fixed). Steady horizontal speed at full tilt θ is v = g·tan(θ)/damping, so
	// 0.43 makes the realistic per-mode tilt angles below land on the Mini 3 Pro's
	// published max speeds: Sport 35°→~16 m/s, Normal 24°→~10 m/s, Cine 15°→~6 m/s.
	public float horizontalDamping = 0.43f;
	// Horizontal velocity-hold (GPS/hover behavior). The sticks command a TARGET
	// horizontal speed in the drone's heading frame rather than a raw tilt, so
	// centered sticks mean "target 0 m/s" → the drone pitches against its own
	// momentum to brake, then holds position instead of coasting/drifting. This is
	// how a real DJI behaves in every mode. Gain is degrees-of-tilt per m/s of
	// velocity error; clamped to each mode's max tilt, so Sport brakes harder than
	// Cinematic automatically.
	public float velocityHoldGain = 8f;
	// After a hard yaw, the carried momentum sits sideways in the new heading frame.
	// Snapping the velocity-hold back to full strength the instant the rudder centers
	// slams in a hard counter-roll to kill that momentum (and brakes too abruptly) —
	// not how a DJI behaves. So the hold fades out INSTANTLY when yaw begins (clean
	// arc), but re-engages GRADUALLY over this time constant once the rudder centers,
	// letting the drone reconcile the momentum smoothly. Larger = gentler / longer
	// slide-out after a yaw.
	public float yawHoldReleaseTau = 0.6f;
	private float yawHoldFade;  // smoothed yaw activity (1 = hold fully suppressed)
	// Stick→attitude smoothing time constant for the active mode (s). Cinematic uses
	// a long tau for the signature eased, glassy response; Sport is near-instant.
	private float currentResponseTau = 0.15f;
	// Attack/release asymmetry for the attitude command. A real drone SNAPS into an
	// aggressive nose-over to accelerate, then eases back toward cruise tilt as it nears
	// target speed (and eases when braking). Symmetric smoothing made the drone slide
	// gently into the acceleration lean — so it gathered full momentum while barely
	// leaning. We shorten tau while the lean is GROWING (attack) and keep the mode's
	// full tau while it RELAXES (release), so the transient lean is sharp and visible
	// without losing the signature smooth stop. Lower = snappier lean-in.
	public float attitudeAttackFactor = 0.25f;
	// Max descent speed (m/s) for the active mode; ascent uses verticalSpeedSensitivity.
	private float descentSpeedSensitivity = 3f;
	private DjiRcInput.DjiFlightMode activeMode = DjiRcInput.DjiFlightMode.Normal;

	// Per-mode flight envelope. Tuned to the DJI Mini 3 / Mini 3 Pro spec sheet:
	// max horizontal speed (via tilt+damping), max yaw rate, max climb/descent, plus
	// attitude/rate-loop gains (snappy→soft) and stick smoothing (sharp→eased).
	private struct FlightModeProfile {
		public float maxTiltAngle;      // deg  — peak lean, sets max horizontal speed
		public float maxYawRate;        // deg/s
		public float maxAscentSpeed;    // m/s  — climb (positive throttle)
		public float maxDescentSpeed;   // m/s  — descent (negative throttle); DJI caps this lower than ascent in Cine
		public float attitudeKp;        // outer attitude-loop gain (snappiness)
		public float rateKp;            // inner rate-loop gain
		public float responseTau;       // s    — stick→attitude smoothing
	}

	private static FlightModeProfile ProfileFor(DjiRcInput.DjiFlightMode mode) {
		switch (mode) {
		// Yaw rates are the DJI Fly app's per-mode defaults for the Mini 3 / Mini 3 Pro
		// (S 130°/s, N 75°/s, C 30°/s); see spec sheet referenced in commit notes.
		// Yaw rates and vertical speeds are the DJI Fly app's per-mode defaults for the
		// Mini 3 / Mini 3 Pro (yaw S 130 / N 75 / C 30 °/s; speeds — see spec sheet).
		// Descent is capped below ascent in Cine (1.5 vs 2 m/s) on the real drone.
		case DjiRcInput.DjiFlightMode.Sport:
			return new FlightModeProfile {
				maxTiltAngle = 35f, maxYawRate = 130f, maxAscentSpeed = 5f, maxDescentSpeed = 5f,
				attitudeKp = 6f, rateKp = 12f, responseTau = 0.08f };
		case DjiRcInput.DjiFlightMode.Cinematic:
			return new FlightModeProfile {
				maxTiltAngle = 15f, maxYawRate = 30f, maxAscentSpeed = 2f, maxDescentSpeed = 1.5f,
				attitudeKp = 2.5f, rateKp = 8f, responseTau = 0.5f };
		default: // Normal
			return new FlightModeProfile {
				maxTiltAngle = 24f, maxYawRate = 75f, maxAscentSpeed = 3f, maxDescentSpeed = 3f,
				attitudeKp = 4f, rateKp = 10f, responseTau = 0.15f };
		}
	}

	private void ApplyFlightMode(DjiRcInput.DjiFlightMode mode) {
		FlightModeProfile p = ProfileFor(mode);
		tiltAngle = p.maxTiltAngle;
		yawSensitivity = p.maxYawRate;
		verticalSpeedSensitivity = p.maxAscentSpeed;
		descentSpeedSensitivity = p.maxDescentSpeed;
		tiltAngleKp = p.attitudeKp;
		tiltRateKp = p.rateKp;
		currentResponseTau = p.responseTau;
		activeMode = mode;
	}

	private PropellersController propellersController;

	void Start () {
		DjiRcInput.EnsureExists ();
		propellersController = GetComponent<PropellersController> ();
		rb = GetComponent<Rigidbody>();

		rb.inertiaTensor = new Vector3(12e-4f, 15e-4f, 10e-4f);
		// Fixed airframe drag — the per-mode speed envelope is set by tilt, not damping.
		rb.linearDamping = horizontalDamping;

		LoadPlayerPrefs ();
		resetYawRef ();
		Dbg.Trace ("phi, theta, psi, phi_ref, theta_ref, psi_ref, p, q, r, p_ref, q_ref, r_ref, torque_x, torque_y, torque_z, vz, vz_ref, thrust_Z");

	}
	
	void FixedUpdate () {

		// Re-tune the flight envelope when the C/N/S switch moves.
		DjiRcInput.DjiFlightMode mode = DjiRcInput.GetFlightMode ();
		if (mode != activeMode) {
			ApplyFlightMode (mode);
		}

		float heightCommandCompensated = 0;
		float heightFeedforwardCompensated = 0;
		Vector3 anglesCommand = Vector3.zero;

		switch (heightControl) {
		case ControlMode.Stabilized:
			heightFeedforwardCompensated = applyAngleCompensation (heightFeedforward);
			heightCommandCompensated = applyAngleCompensation (controlVerticalSpeed ());
			break;
		case ControlMode.Manual:
			heightFeedforwardCompensated = heightFeedforward + controlThrottle ();
			heightCommandCompensated = 0;
			break;
		}
		switch (anglesControl) {
		case ControlMode.Stabilized:
			anglesCommand = controlAngles ();
			break;
		case ControlMode.Manual:
			anglesCommand = controlRates ();
			break;
		}

		propellersController.MixRPM (heightFeedforwardCompensated, heightCommandCompensated, anglesCommand.x, anglesCommand.y, anglesCommand .z);
//		Dbg.Trace (rb.angularVelocity.ToString());
		Vector3 f = propellersController.getTotalForce();
		Vector3 t = propellersController.getTotalTorque();
		rb.AddRelativeForce (f);
		rb.AddRelativeTorque (t);
		Dbg.Trace (string.Format("{0:0.0000000}, {1:0.0000000}, {2:0.0000000}, {3:0.0000000}, {4:0.0000000}, {5:0.0000000}, " +
		                         "{6:0.0000000}, {7:0.0000000}, {8:0.0000000}, {9:0.0000000}, {10:0.0000000}, {11:0.0000000}, " + 
		                         "{12:0.0000000}, {13:0.0000000}, {14:0.0000000}, {15:0.0000000}, {16:0.0000000}, {17:0.0000000}", 
		                         transform.eulerAngles.z, transform.eulerAngles.x, transform.eulerAngles.y, rollRef, pitchRef, yawRef,
		                         -rb.angularVelocity.z, -rb.angularVelocity.x, rb.angularVelocity.y,
		                         angularRatesRef.x, angularRatesRef.y, angularRatesRef.z, -t.z, -t.x, t.y,
		                         rb.linearVelocity.y, verticalSpeedRef, f.y));
		acceleration = transform.rotation * f / rb.mass - 9.81f*Vector3.up;
	}

	float controlThrottle() {
		float userInput = DjiRcInput.GetAxisValue ("Throttle") * (invertAxisT ? -1 : 1);
		float throttle = heightSensitivity * userInput;
		return throttle;
	}

	float controlVerticalSpeed() {
		float userInput = DjiRcInput.GetAxisValue ("Throttle") * (invertAxisT ? -1 : 1);
		if (Mathf.Abs (userInput) > 0.02f) {
			// Pilot is commanding a climb/descent: stick sets a vertical-speed target.
			// Asymmetric vertical envelope: climb and descent are capped independently
			// (DJI limits descent below ascent in Cine — 1.5 vs 2 m/s).
			altitudeHoldActive = false;
			float rate = userInput >= 0f ? verticalSpeedSensitivity : descentSpeedSensitivity;
			verticalSpeedRef = rate * userInput;
		} else {
			// Stick centered: hold the altitude captured on release. The outer P loop
			// turns height error into a vertical-speed command, so the drone actively
			// returns to its setpoint instead of sagging under the hover-thrust model.
			if (!altitudeHoldActive) {
				altitudeHoldActive = true;
				altitudeHoldRef = transform.position.y;
			}
			float altError = altitudeHoldRef - transform.position.y;
			verticalSpeedRef = Mathf.Clamp (altitudeHoldKp * altError, -descentSpeedSensitivity, verticalSpeedSensitivity);
		}
		return heightLoop(verticalSpeedRef);
	}

	float heightLoop(float verticalSpeedRef) {
		float verticalSpeed = rb.linearVelocity.y;
		float Cz = 0.4f;
		return verticalSpeedKp * (verticalSpeedRef - verticalSpeed) + Cz*verticalSpeed;
	}

	float applyAngleCompensation(float heightCommand) {
		float coscos = Mathf.Cos (transform.eulerAngles.x*Mathf.Deg2Rad) * Mathf.Cos (transform.eulerAngles.z*Mathf.Deg2Rad);
		if (coscos > 0) {
			return heightCommand / Mathf.Sqrt (coscos);
		} else {
			return 0;
		}
	}

	Vector3 controlRates() {
		float userRudderInput = DjiRcInput.GetAxisValue ("Rudder") * (invertAxisR ? -1 : 1);
		float userAileronInput = DjiRcInput.GetAxisValue ("Aileron") * (invertAxisA ? -1 : 1);
		float userElevatorInput = DjiRcInput.GetAxisValue ("Elevator") * (invertAxisE ? -1 : 1);

		if (squareMapping) {
			userRudderInput *= Mathf.Abs(userRudderInput);
			userAileronInput *= Mathf.Abs(userAileronInput);
			userElevatorInput *= Mathf.Abs(userElevatorInput);
		}

		float rollRateRef = rollSensitivity * Mathf.Deg2Rad * userAileronInput;
		float pitchRateRef = -pitchSensitivity * Mathf.Deg2Rad * userElevatorInput;
		float yawRateRef = yawSensitivity * Mathf.Deg2Rad * userRudderInput;
		angularRatesRef = new Vector3 (rollRateRef, pitchRateRef, yawRateRef);

		return rateLoop (angularRatesRef);
	}

	Vector3 controlAngles() {
		float userRudderInput = DjiRcInput.GetAxisValue ("Rudder") * (invertAxisR ? -1 : 1);
		float userAileronInput = DjiRcInput.GetAxisValue ("Aileron") * (invertAxisA ? -1 : 1);
		float userElevatorInput = DjiRcInput.GetAxisValue ("Elevator") * (invertAxisE ? -1 : 1);

		if (squareMapping) {
			userRudderInput *= Mathf.Abs(userRudderInput);
			userAileronInput *= Mathf.Abs(userAileronInput);
			userElevatorInput *= Mathf.Abs(userElevatorInput);
		}

		// --- Velocity-command / position-hold (DJI GPS behavior) ---
		// Sticks set a target horizontal velocity (heading frame); the controller
		// solves for the tilt that drives the drone toward it. Centered sticks ⇒
		// target 0 ⇒ active braking then hover-hold, instead of coasting away.
		float maxSpeed = 9.81f * Mathf.Tan (tiltAngle * Mathf.Deg2Rad) / Mathf.Max (1e-4f, horizontalDamping);
		float vxTarget = userAileronInput * maxSpeed;   // +x = drone's right
		float vzTarget = userElevatorInput * maxSpeed;  // +z = drone's forward

		// Current horizontal velocity rotated into the heading (yaw-only) frame.
		Quaternion heading = Quaternion.Euler (0f, transform.eulerAngles.y, 0f);
		Vector3 vWorld = rb.linearVelocity; vWorld.y = 0f;
		Vector3 vBody = Quaternion.Inverse (heading) * vWorld;

		// Feedforward = the steady tilt that sustains the target speed against drag
		// (so full stick still reaches the mode's true max speed/tilt), plus a
		// proportional term on velocity error that accelerates and, crucially, brakes.
		// While yawing, fade the proportional term out: otherwise the carried momentum
		// re-projects into the spinning heading frame as "sideways" velocity and the
		// hold actively cancels it, snapping the drone into a pivot. Fading it lets
		// inertia carry the velocity through a real arc. The fade attacks INSTANTLY
		// (yaw starts → hold off) but RELEASES gradually (rudder centers → hold ramps
		// back over yawHoldReleaseTau), so the now-sideways momentum reconciles smoothly
		// instead of triggering a hard counter-roll and over-fast brake on yaw release.
		float yawActivity = Mathf.Clamp01 (Mathf.Abs (userRudderInput));
		if (yawActivity >= yawHoldFade) {
			yawHoldFade = yawActivity;  // instant attack
		} else {
			yawHoldFade = Mathf.Lerp (yawHoldFade, yawActivity,
				1f - Mathf.Exp (-Time.deltaTime / Mathf.Max (1e-4f, yawHoldReleaseTau)));  // slow release
		}
		float holdGain = velocityHoldGain * (1f - yawHoldFade);
		float ffRoll = Mathf.Atan (horizontalDamping * vxTarget / 9.81f) * Mathf.Rad2Deg;
		float ffPitch = Mathf.Atan (horizontalDamping * vzTarget / 9.81f) * Mathf.Rad2Deg;
		float targetRoll = Mathf.Clamp (ffRoll + holdGain * (vxTarget - vBody.x), -tiltAngle, tiltAngle);
		float targetPitch = -Mathf.Clamp (ffPitch + holdGain * (vzTarget - vBody.z), -tiltAngle, tiltAngle);

		// Ease the commanded attitude toward the target with a per-mode time constant
		// — Cinematic's long tau gives the signature smooth, floaty stop; Sport bites.
		// Asymmetric: when the lean is GROWING (|target| > |current|, i.e. accelerating)
		// use a shorter tau so the drone snaps into the acceleration lean and the
		// transient nose-over is large and visible; when RELAXING/braking use the full
		// mode tau for the smooth, floaty settle. Per-axis so roll and pitch attack
		// independently.
		// Attack = leaning FURTHER in the same direction (accelerating): snap. A sign
		// reversal (braking / pitching back to stop) keeps the full mode tau so the stop
		// stays smooth and floaty.
		bool rollAttack = (targetRoll * rollRef >= 0f) && (Mathf.Abs (targetRoll) > Mathf.Abs (rollRef));
		bool pitchAttack = (targetPitch * pitchRef >= 0f) && (Mathf.Abs (targetPitch) > Mathf.Abs (pitchRef));
		float rollTau = rollAttack ? currentResponseTau * attitudeAttackFactor : currentResponseTau;
		float pitchTau = pitchAttack ? currentResponseTau * attitudeAttackFactor : currentResponseTau;
		float rollSmooth = 1f - Mathf.Exp (-Time.deltaTime / Mathf.Max (1e-4f, rollTau));
		float pitchSmooth = 1f - Mathf.Exp (-Time.deltaTime / Mathf.Max (1e-4f, pitchTau));
		rollRef = Mathf.Lerp (rollRef, targetRoll, rollSmooth);
		pitchRef = Mathf.Lerp (pitchRef, targetPitch, pitchSmooth);
		yawRef += yawSensitivity * userRudderInput*Time.deltaTime;
		if ((lastUserRudderInput != 0) && (userRudderInput == 0)) {
			yawRef += angularRatesRef.z*1/yawRateKp;
		}
		lastUserRudderInput = userRudderInput;

		return quaternionLoop (Quaternion.Euler(-pitchRef, yawRef, -rollRef));
	}

	Vector3 quaternionLoop(Quaternion quaternionRef) {
		Quaternion quaternionEst = transform.rotation;
		Quaternion quaternionError = Quaternion.Inverse (quaternionEst)*quaternionRef;
		Vector3 axis = Vector3.zero; float angle = 0;
		quaternionError.ToAngleAxis (out angle, out axis);
		if (angle > 180) angle -= 360;
		if (angle < -180) angle += 180;
		if (double.IsInfinity(axis.magnitude))
			axis = Vector3.zero;
		angularRatesRef = angle * Mathf.Deg2Rad * (new Vector3(-axis.z, -axis.x, axis.y));
		angularRatesRef.x *= tiltAngleKp;
		angularRatesRef.y *= tiltAngleKp;
		angularRatesRef.z *= yawAngleKp;
		return rateLoop (angularRatesRef);
	}

	Vector3 rateLoop(Vector3 angularRatesRef) {
		Vector3 omega = transform.InverseTransformDirection(rb.angularVelocity);
		float rollCommand = tiltRateKp * (angularRatesRef.x + omega.z);
		float pitchCommand = tiltRateKp * (angularRatesRef.y + omega.x);
		float yawCommand = yawRateKp * (angularRatesRef.z - omega.y);
		return new Vector3 (rollCommand, pitchCommand, yawCommand);
	}

	public void resetYawRef() {
		yawRef = transform.eulerAngles.y;
		// Drop the altitude hold so it re-captures the (post-reset) spawn height on the
		// next centered-throttle frame instead of pulling back to the pre-reset altitude.
		altitudeHoldActive = false;
	}

	public void LoadPlayerPrefs()
	{
		if (PlayerPrefs.HasKey("tiltSensitivity")) {
			rollSensitivity = PlayerPrefs.GetFloat("tiltSensitivity");
			pitchSensitivity = PlayerPrefs.GetFloat("tiltSensitivity");
		}
		if (PlayerPrefs.HasKey("yawSensitivity")) {
			yawSensitivity = PlayerPrefs.GetFloat("yawSensitivity");
		}
		if (PlayerPrefs.HasKey("heightSensitivity")) {
			heightSensitivity = PlayerPrefs.GetFloat("heightSensitivity");
		}
		if (PlayerPrefs.HasKey("squareMapping")) {
			squareMapping = (PlayerPrefs.GetInt("squareMapping") > 0);
		}
		if (PlayerPrefs.HasKey("invertAxisT")) {
			invertAxisT = (PlayerPrefs.GetInt("invertAxisT") > 0);
		}
		if (PlayerPrefs.HasKey("invertAxisR")) {
			invertAxisR = (PlayerPrefs.GetInt("invertAxisR") > 0);
		}
		if (PlayerPrefs.HasKey("invertAxisE")) {
			invertAxisE = (PlayerPrefs.GetInt("invertAxisE") > 0);
		}
		if (PlayerPrefs.HasKey("invertAxisA")) {
			invertAxisA = (PlayerPrefs.GetInt("invertAxisA") > 0);
		}
		if (PlayerPrefs.HasKey("tiltRateKp")) {
			tiltRateKp = PlayerPrefs.GetFloat("tiltRateKp");
		}
		if (PlayerPrefs.HasKey("yawRateKp")) {
			yawRateKp = PlayerPrefs.GetFloat("yawRateKp");
		}
		if (PlayerPrefs.HasKey("enableStabilization")) {
			bool enableStabilization = (PlayerPrefs.GetInt("enableStabilization") > 0);
			if (enableStabilization) {
				anglesControl = ControlMode.Stabilized;
				heightControl = ControlMode.Stabilized;
			} else {
				anglesControl = ControlMode.Manual;
				heightControl = ControlMode.Manual;
			}
		}
		if (PlayerPrefs.HasKey("tiltAngle")) {
			tiltAngle = PlayerPrefs.GetFloat("tiltAngle");
		}
		if (PlayerPrefs.HasKey("verticalSpeed")) {
			verticalSpeedSensitivity = PlayerPrefs.GetFloat("verticalSpeed");
		}
		if (PlayerPrefs.HasKey("tiltAngleKp")) {
			tiltAngleKp = PlayerPrefs.GetFloat("tiltAngleKp");
		}
		if (PlayerPrefs.HasKey("yawAngleKp")) {
			yawAngleKp = PlayerPrefs.GetFloat("yawAngleKp");
		}
		if (PlayerPrefs.HasKey("verticalSpeedKp")) {
			verticalSpeedKp = PlayerPrefs.GetFloat("verticalSpeedKp");
		}

		// The DJI flight mode owns the flight envelope (tilt, yaw rate, vertical
		// speed, attitude/rate gains), so re-assert the active mode after loading
		// prefs. This keeps the per-mode Mini 3 dynamics authoritative even when the
		// options menu reloads prefs at runtime.
		ApplyFlightMode (DjiRcInput.GetFlightMode ());
	}

	public Vector3 getAcceleration()
	{
		return acceleration;
	}

	// ---- Flight-mode overlay (top-center banner: NORMAL / SPORT / CINEMATIC) ----
	private GUIStyle modeBannerStyle;
	private Texture2D modeBannerTex;

	void OnGUI()
	{
		if (modeBannerTex == null) {
			modeBannerTex = new Texture2D (1, 1, TextureFormat.RGBA32, false);
			modeBannerTex.SetPixel (0, 0, Color.white);
			modeBannerTex.Apply ();
			modeBannerTex.hideFlags = HideFlags.HideAndDontSave;
		}
		if (modeBannerStyle == null) {
			modeBannerStyle = new GUIStyle {
				fontSize = 18,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			modeBannerStyle.normal.textColor = Color.white;
		}

		string label;
		Color accent;
		switch (activeMode) {
		case DjiRcInput.DjiFlightMode.Sport:
			label = "SPORT";
			accent = new Color (0.90f, 0.32f, 0.24f, 0.95f);
			break;
		case DjiRcInput.DjiFlightMode.Cinematic:
			label = "CINEMATIC";
			accent = new Color (0.20f, 0.62f, 0.66f, 0.95f);
			break;
		default:
			label = "NORMAL";
			accent = new Color (0.24f, 0.55f, 0.85f, 0.95f);
			break;
		}

		const float w = 170f;
		const float h = 34f;
		Rect r = new Rect ((Screen.width - w) / 2f, 16f, w, h);

		Color prev = GUI.color;
		GUI.color = new Color (0.07f, 0.08f, 0.10f, 0.85f);
		GUI.DrawTexture (r, modeBannerTex);
		GUI.color = accent;
		GUI.DrawTexture (new Rect (r.x, r.yMax - 3f, r.width, 3f), modeBannerTex);  // accent underline
		GUI.color = prev;
		GUI.Label (r, label, modeBannerStyle);
	}
}
