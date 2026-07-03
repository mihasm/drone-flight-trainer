using UnityEngine;

/// <summary>
/// Minimal in-game overlay for picking a map. Toggle with the configured key
/// (default M). Uses OnGUI to match the project's existing HUD overlays and to
/// avoid needing a Canvas in the Core scene.
/// </summary>
[RequireComponent(typeof(MapManager))]
public class MapSelector : MonoBehaviour {

	public KeyCode toggleKey = KeyCode.M;

	private bool open;
	private MapManager manager;
	private GUIStyle titleStyle;
	private GUIStyle buttonStyle;

	void Awake() {
		manager = GetComponent<MapManager>();
	}

	void Update() {
		if (Input.GetKeyDown(toggleKey)) open = !open;
	}

	void OnGUI() {
		if (!open || manager == null || manager.maps == null) return;

		if (titleStyle == null) {
			titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
			buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
		}

		const float w = 280f;
		float h = 70f + manager.maps.Length * 44f;
		float x = (Screen.width - w) * 0.5f;
		float y = (Screen.height - h) * 0.5f;

		GUI.Box(new Rect(x, y, w, h), GUIContent.none);
		GUILayout.BeginArea(new Rect(x + 16, y + 12, w - 32, h - 24));
		GUILayout.Label("Select Map", titleStyle);
		GUILayout.Space(8);

		for (int i = 0; i < manager.maps.Length; i++) {
			string label = manager.maps[i].displayName;
			if (i == manager.CurrentMapIndex) label += "  ✓";
			GUI.enabled = !manager.IsBusy && i != manager.CurrentMapIndex;
			if (GUILayout.Button(label, buttonStyle, GUILayout.Height(38))) {
				manager.LoadMap(i);
				open = false;
			}
		}
		GUI.enabled = true;

		GUILayout.Space(6);
		GUILayout.Label(manager.IsBusy ? "Loading..." : $"Press {toggleKey} to close");
		GUILayout.EndArea();
	}
}
