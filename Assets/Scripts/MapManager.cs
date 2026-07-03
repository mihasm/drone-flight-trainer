using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the player rig (drone, cameras, input, UI) alive in the Core scene and
/// swaps map scenes additively underneath it. Each map scene contains only
/// environment; an optional GameObject named "MapSpawn" marks where the drone
/// should be placed when that map loads.
/// </summary>
public class MapManager : MonoBehaviour {

	[System.Serializable]
	public class MapEntry {
		public string displayName;   // shown in the selector
		public string sceneName;     // scene file name (must be in Build Settings)
	}

	// Defaulted in code so no inspector wiring is required. Add new maps here
	// (and to EditorBuildSettings) — that's all it takes to register a map.
	public MapEntry[] maps = new MapEntry[] {
		new MapEntry { displayName = "Arena", sceneName = "Map_Arena" },
	};

	[Tooltip("Index of the map loaded on startup.")]
	public int defaultMapIndex = 0;

	public static MapManager Instance { get; private set; }

	public int CurrentMapIndex { get; private set; } = -1;
	public bool IsBusy { get; private set; }

	private string loadedMapScene;

	void Awake() {
		if (Instance != null && Instance != this) {
			Destroy(gameObject);
			return;
		}
		Instance = this;
	}

	void Start() {
		if (maps == null || maps.Length == 0) return;

		// If a map scene is already loaded (e.g. Play was pressed directly in a map
		// scene, which bootstrapped this Core scene), adopt it instead of loading
		// the default on top of it.
		int already = FindLoadedMapIndex();
		if (already >= 0) {
			StartCoroutine(AdoptRoutine(already));
			return;
		}

		LoadMap(Mathf.Clamp(defaultMapIndex, 0, maps.Length - 1));
	}

	/// <summary>Index of a map (from <see cref="maps"/>) that is already loaded, or -1.</summary>
	private int FindLoadedMapIndex() {
		for (int i = 0; i < SceneManager.sceneCount; i++) {
			Scene scene = SceneManager.GetSceneAt(i);
			if (!scene.isLoaded) continue;
			for (int m = 0; m < maps.Length; m++) {
				if (maps[m].sceneName == scene.name) return m;
			}
		}
		return -1;
	}

	/// <summary>Take ownership of a map scene that's already loaded (no load/unload).</summary>
	private IEnumerator AdoptRoutine(int index) {
		IsBusy = true;
		string target = maps[index].sceneName;

		Scene mapScene = SceneManager.GetSceneByName(target);
		if (mapScene.IsValid()) SceneManager.SetActiveScene(mapScene);

		loadedMapScene = target;
		CurrentMapIndex = index;

		// Wait one frame so the rig's own Awake/Start has run before we move it.
		yield return null;
		RespawnPlayer(mapScene);
		IsBusy = false;
	}

	/// <summary>Switch to the map at the given index (no-op if already there or busy).</summary>
	public void LoadMap(int index) {
		if (IsBusy) return;
		if (maps == null || index < 0 || index >= maps.Length) return;
		if (index == CurrentMapIndex) return;
		StartCoroutine(SwitchRoutine(index));
	}

	private IEnumerator SwitchRoutine(int index) {
		IsBusy = true;
		string target = maps[index].sceneName;

		// Load the new map additively.
		AsyncOperation load = SceneManager.LoadSceneAsync(target, LoadSceneMode.Additive);
		if (load == null) {
			Debug.LogError($"[MapManager] Could not load scene '{target}'. Is it in Build Settings?");
			IsBusy = false;
			yield break;
		}
		while (!load.isDone) yield return null;

		Scene newScene = SceneManager.GetSceneByName(target);
		// Make the new map the active scene so its lighting/skybox apply.
		if (newScene.IsValid()) SceneManager.SetActiveScene(newScene);

		// Unload the previous map (the Core scene with the rig stays loaded).
		if (!string.IsNullOrEmpty(loadedMapScene) && loadedMapScene != target) {
			Scene old = SceneManager.GetSceneByName(loadedMapScene);
			if (old.IsValid() && old.isLoaded) {
				AsyncOperation unload = SceneManager.UnloadSceneAsync(old);
				while (unload != null && !unload.isDone) yield return null;
			}
		}

		loadedMapScene = target;
		CurrentMapIndex = index;

		RespawnPlayer(newScene);
		IsBusy = false;
	}

	/// <summary>Place the drone at the map's MapSpawn (if present) and kill its momentum.</summary>
	private void RespawnPlayer(Scene mapScene) {
		GameObject player = GameObject.FindWithTag("Player");
		if (player == null) { Debug.LogWarning("[MapManager] No GameObject tagged 'Player' found."); return; }

		Transform spawn = FindSpawn(mapScene);
		if (spawn == null) {
			Debug.LogWarning($"[MapManager] No 'MapSpawn' found in scene '{mapScene.name}'.");
			return;
		}

		Rigidbody rb = player.GetComponent<Rigidbody>();
		if (rb != null) {
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
			rb.position = spawn.position;
			rb.rotation = spawn.rotation;
		}
		player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);

		// Make this map's spawn the drone's reset point too, so they always agree.
		ResetDrone reset = player.GetComponent<ResetDrone>();
		if (reset != null) reset.SetSpawn(spawn.position, spawn.rotation);
	}

	private Transform FindSpawn(Scene mapScene) {
		if (!mapScene.IsValid()) return null;
		foreach (GameObject root in mapScene.GetRootGameObjects()) {
			if (root.name == "MapSpawn") return root.transform;
			Transform child = root.transform.Find("MapSpawn");
			if (child != null) return child;
		}
		return null;
	}
}
