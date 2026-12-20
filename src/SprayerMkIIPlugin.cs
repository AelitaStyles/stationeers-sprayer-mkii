// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using StationeersMods.Interface;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// BepInEx entry point for Sprayer MkII. Binds and sanitises mod settings,
/// registers localisation/recipe hooks, applies all Harmony patches, and
/// ticks the continuous spray audio loop while whole-network painting is active.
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

	internal static ManualLogSource Log { get; private set; }
	internal static Mod BoosterMod { get; private set; }
	internal static ModLifecycle Lifecycle { get; } = new();
	internal static ConfigEntry<float> PaintCanCapacityMultiplier { get; private set; }
	internal static ConfigEntry<float> SprayGunEfficiency { get; private set; }
	internal static ConfigEntry<KeyCode> SinglePaintModifierKey { get; private set; }
	internal static ConfigEntry<string> StripePattern { get; private set; }

	private Harmony _harmony;

	/// <summary>Returns the configured paint can capacity multiplier clamped to 1..100.</summary>
	internal static float GetSanitisedCanCapacityMultiplier() =>
		SanitiseFloat(PaintCanCapacityMultiplier?.Value ?? 5f, 1f, 100f, 5f);

	/// <summary>Returns the configured Spray Gun efficiency multiplier clamped to 1..32.</summary>
	internal static float GetSanitisedSprayGunEfficiency(float fallback = 6f) =>
		SanitiseFloat(SprayGunEfficiency?.Value ?? fallback, 1f, 32f, fallback);

	/// <summary>Returns the configured single-segment modifier key, falling back to LeftShift if invalid.</summary>
	internal static KeyCode GetSanitisedSinglePaintKey() {
		var key = SinglePaintModifierKey?.Value ?? KeyCode.LeftShift;
		return Enum.IsDefined(typeof(KeyCode), key) ? key : KeyCode.LeftShift;
	}

	/// <summary>Clamps <paramref name="value"/> to [<paramref name="min"/>, <paramref name="max"/>], replacing NaN/Infinity with <paramref name="fallback"/>.</summary>
	internal static float SanitiseFloat(float value, float min, float max, float fallback) =>
		ThingLifetime.SanitizeFloat(value, fallback, min, max);

	/// <summary>
	/// Binds and sanitises configuration, registers multiplayer sync and lifecycle hooks, and applies Harmony patches.
	/// </summary>
	private void Awake() {
		Log = Logger;

		try {
			PaintCanCapacityMultiplier = Config.Bind(
				"Paint Cans",
				"CapacityMultiplier",
				5f,
				new ConfigDescription(
					"Paint can capacity multiplier (5x = 100 hand sprays).",
					new AcceptableValueRange<float>(1f, 100f)
				)
			);

			SprayGunEfficiency = Config.Bind(
				"Spray Gun",
				"Efficiency",
				6f,
				new ConfigDescription(
					"Spray Gun efficiency over hand spraying (6x with 5x cans = 600 sprays).",
					new AcceptableValueRange<float>(1f, 32f)
				)
			);

			SinglePaintModifierKey = Config.Bind(
				"Spray Gun",
				"SinglePaintModifierKey",
				KeyCode.LeftShift,
				new ConfigDescription(
					"Hold to paint one segment instead of the whole network."
				)
			);

			StripePattern = Config.Bind(
				"Spray Gun",
				"StripePattern",
				"PPS",
				new ConfigDescription(
					"Dual-can stripe pattern. P/1 = primary, S/2 = secondary (max 16 steps)."
				)
			);

			// Clamp out-of-range or NaN values if the config file was edited manually.
			var cleanCap = GetSanitisedCanCapacityMultiplier();
			if (!Mathf.Approximately(PaintCanCapacityMultiplier.Value, cleanCap) || float.IsNaN(PaintCanCapacityMultiplier.Value)) {
				PaintCanCapacityMultiplier.Value = cleanCap;
			}
			var cleanEff = GetSanitisedSprayGunEfficiency();
			if (!Mathf.Approximately(SprayGunEfficiency.Value, cleanEff) || float.IsNaN(SprayGunEfficiency.Value)) {
				SprayGunEfficiency.Value = cleanEff;
			}

			PaintCanCapacityMultiplier.SettingChanged += (_, _) => PrefabPatches.RefreshSprayCans();
			SprayGunEfficiency.SettingChanged += (_, _) => PrefabPatches.RefreshSprayGuns();

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			MultiplayerSync.Register(BoosterMod);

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
