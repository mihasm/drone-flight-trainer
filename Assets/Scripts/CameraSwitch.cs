using System;
using UnityEngine;
using UnityEngine.UI;
using UnityStandardAssets.Cameras;

public class CameraSwitch : MonoBehaviour
{
    public GameObject[] objects;
	public Camera FPVCamera;
	public GameObject target;

	// Which camera is active on start. Index into `objects`:
	// 0 = Follow (third-person), 1 = FPV (first-person), 2 = CCTV.
	public int defaultCameraIndex = 1;

    private int m_CurrentActiveObject;

    private void SetActiveCamera(int index)
    {
        for (int i = 0; i < objects.Length; i++)
        {
            objects[i].SetActive(i == index);
        }

        m_CurrentActiveObject = index;
    }

    public void NextCamera()
    {
        int nextactiveobject = m_CurrentActiveObject + 1 >= objects.Length ? 0 : m_CurrentActiveObject + 1;
        SetActiveCamera(nextactiveobject);
    }


	public void Start() {
		LoadPlayerPrefs ();
		// Start on the configured default view (FPV) and keep the cycle counter in
		// sync, so the first camera-switch press advances from there rather than
		// repeating the current view.
		if (objects != null && objects.Length > 0) {
			SetActiveCamera (Mathf.Clamp (defaultCameraIndex, 0, objects.Length - 1));
		}
		// Single-player: wire the cameras to the pre-placed scene drone. (The removed
		// multiplayer spawner used to call AttachToTarget on the freshly spawned drone.)
		if (target != null) {
			AttachToTarget (target);
			// Point every follow-style camera rig (e.g. AutoCam) at the drone.
			foreach (GameObject obj in objects) {
				if (obj == null) continue;
				AbstractTargetFollower follower = obj.GetComponentInChildren<AbstractTargetFollower> (true);
				if (follower != null) {
					follower.SetTarget (target.transform);
				}
			}
		}
	}

	public void AttachToTarget(GameObject drone) {
		target = drone;
		FPVCamera.transform.parent = drone.transform;
		FPVCamera.transform.localPosition = new Vector3 (0, 0.07f, 0.32f);

	}

	public void Update()
	{
		bool next = DjiRcInput.GetButtonDownValue ("CameraSwitch");
		if (next) {
			NextCamera ();
		}
	}

	public void LoadPlayerPrefs() {
		if (PlayerPrefs.HasKey("cameraTilt")) {
			FPVCamera.transform.localEulerAngles = new Vector3(-PlayerPrefs.GetFloat("cameraTilt"),0,0);
		}
		if (PlayerPrefs.HasKey("cameraFOV")) {
			FPVCamera.fieldOfView = PlayerPrefs.GetFloat("cameraFOV");
		}
	}

}
