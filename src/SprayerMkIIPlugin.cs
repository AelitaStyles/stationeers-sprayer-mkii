// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using StationeersMods.Interface;

namespace SprayerMkII;

/// <summary>
/// BepInEx entry point for Sprayer MkII. Binds configuration, registers multiplayer sync and
/// lifecycle hooks, applies Harmony patches, and ticks continuous spray audio while whole-network
/// painting is active.
/// </summary>
[StationeersMod(PluginGuid, PluginName, PluginVersion)]
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class SprayerMkIIPlugin : BaseUnityPlugin {
	/// <summary>Unique BepInEx / LaunchPad plugin GUID.</summary>
	public const string PluginGuid = ThisAssembly.ModInfo.AssemblyGuid;

	/// <summary>Human-readable mod name.</summary>
	public const string PluginName = ThisAssembly.ModInfo.AssemblyName;

	/// <summary>Semantic version string stamped from git tags.</summary>
	public const string PluginVersion = ThisAssembly.ModInfo.Version;

	/// <summary>Full git-describe version string including commit hash and dirty state.</summary>
	public const string PluginVersionGit = ThisAssembly.ModInfo.VersionGit;

	/// <summary>ISO-8601 local build timestamp.</summary>
	public static readonly string PluginBuildTime = ThingLifetime.FormatLocalBuildTime(ThisAssembly.ModInfo.BuiltTime);

	/// <summary>BepInEx log source bound during <see cref="Awake"/>.</summary>
	internal static ManualLogSource Log { get; private set; }

	/// <summary>LaunchPadBooster mod handle owning version validation and join sync.</summary>
	internal static Mod BoosterMod { get; private set; }

	/// <summary>Shared lifecycle registry coordinating world, prefab, and shutdown hooks.</summary>
	internal static ModLifecycle Lifecycle { get; } = new();

	private Harmony _harmony;

	/// <summary>
	/// Initialises configuration, multiplayer sync, lifecycle hooks, and Harmony patches.
	/// </summary>
	private void Awake() {
		Log = Logger;

		try {
			SprayerMkIIConfig.Initialize(Config);

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			SprayerMkIINetwork.Register(BoosterMod);

			SprayerMkIILifecycle.Register(Lifecycle);

			Logger.LogInfo($"[{PluginName}] Loaded {PluginVersionGit} (built {PluginBuildTime})");

			_harmony = new Harmony(PluginGuid);
			_harmony.PatchAll();
			Lifecycle.Patch(_harmony, ex => Log?.LogError($"[{PluginName}] Lifecycle callback failed: {ex}"));
		} catch (Exception ex) {
			Logger.LogError($"[{PluginName}] Failed to initialise: {ex}");
		}
	}

	/// <summary>Ticks the continuous spray hiss audio loop while local network painting is active.</summary>
	private void Update() {
		if (_harmony != null) {
			SprayPatches.TickSprayAudio();
		}
	}

	/// <summary>Runs shutdown cleanup and removes all Harmony patches when the plugin unloads.</summary>
	private void OnDestroy() {
		Lifecycle.RunShutdown(ex => Log?.LogError($"[{PluginName}] Shutdown callback failed: {ex}"));
		Lifecycle.Clear();
		_harmony?.UnpatchSelf();
		_harmony = null;
	}
}
