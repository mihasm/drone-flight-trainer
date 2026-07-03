using UnityEngine;
using System.Collections;

public class DroneStyle : MonoBehaviour {

	public GameObject nose;
	public GameObject top;
	public GameObject propFL;
	public GameObject propFR;

	static public Color bebopBlue = new Color (5 / 255.0f, 116 / 255.0f, 186 / 255.0f);
	static public Color bebopRed = new Color (240 / 255.0f, 40 / 255.0f, 30 / 255.0f);
	static public Color bebopYellow = new Color (215 / 255.0f, 170 / 255.0f, 60 / 255.0f);

	private Color droneColor = bebopBlue;

	public void SetColor(Color color) {
		droneColor = color;
		Apply (nose);
		Apply (top);
		Apply (propFL);
		Apply (propFR);
	}

	// URP/Lit exposes the tint as "_BaseColor"; legacy Standard used "_Color".
	// Set both so the recolour works regardless of the material's shader.
	private void Apply(GameObject go) {
		var mat = go.GetComponent<Renderer> ().material;
		if (mat.HasProperty ("_BaseColor")) mat.SetColor ("_BaseColor", droneColor);
		if (mat.HasProperty ("_Color")) mat.SetColor ("_Color", droneColor);
	}

	public Color GetColor() {
		return droneColor;
	}

	public static Color PickRandomColor () {
		Color[] colorsList = {bebopBlue, bebopRed, bebopYellow};
		return colorsList[Random.Range(0, colorsList.Length)];
	}
}
