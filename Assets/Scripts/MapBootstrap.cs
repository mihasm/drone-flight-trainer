using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lets you press Play directly in a map scene. Map scenes are environment-only —
/// the player rig, cameras and <see cref="MapManager"/> live in the Core scene.
/// When a map scene is loaded on its own (no Core present), this loads Core
/// additively so the cameras exist and MapManager takes over. It's a no-op when
/// the map was loaded by MapManager (normal startup or a runtime map switch).
/// Put one of these on a GameObject in every map scene.
/// </summary>
[DefaultExecutionOrder(-100)]
public class MapBootstrap : MonoBehaviour {

	[Tooltip("Name of the Core scene that holds the rig, cameras and MapManager.")]
	public string coreSceneName = "MainScene";

	void Awake() {
		// Core already in charge (launched normally, or this map was loaded by a
		// runtime switch) — nothing to do.
		if (MapManager.Instance != null) return;
		if (SceneManager.GetSceneByName(coreSceneName).isLoaded) return;

		// Pressed Play directly in this map scene: bring in the Core rig. MapManager
		// will see this scene already loaded and adopt it instead of reloading.
		SceneManager.LoadScene(coreSceneName, LoadSceneMode.Additive);
	}
}
