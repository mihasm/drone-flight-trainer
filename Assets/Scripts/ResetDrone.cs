using UnityEngine;
using System.Collections;

public class ResetDrone : MonoBehaviour {
	private Vector3 initialPosition;
	private Quaternion initialRotation;

	// Use this for initialization
	void Start () {
		initialPosition = transform.position;
		initialRotation = transform.rotation;
	}

	/// <summary>
	/// Override the reset point. Called by MapManager when a map loads so that
	/// "reset" returns the drone to the current map's MapSpawn rather than to
	/// wherever the drone happened to sit in the Core scene at startup.
	/// </summary>
	public void SetSpawn(Vector3 position, Quaternion rotation) {
		initialPosition = position;
		initialRotation = rotation;
	}

	// Update is called once per frame
	void Update () {
		if (DjiRcInput.GetButtonDownValue ("Restart")) {
			Restart();
		}
	}

	public void Restart() {
		transform.position = initialPosition;
		transform.rotation = initialRotation;
		GetComponent<Rigidbody> ().linearVelocity = Vector3.zero;
		GetComponent<Rigidbody> ().angularVelocity = Vector3.zero;
		GetComponent<ControllerManager> ().resetYawRef();
	}
}
