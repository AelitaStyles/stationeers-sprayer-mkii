// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx.Configuration;
using Stationeers.ModKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Binds, sanitises, and caches BepInEx configuration entries for Sprayer MkII,
/// managing runtime <see cref="ConfigEntryBase.SettingChanged"/> subscriptions cleanly.
/// </summary>
internal static class SprayerMkIIConfig {
	/// <summary>Default paint can capacity multiplier.</summary>
	internal const float DefaultCanCapacityMultiplier = 5f;
	/// <summary>Minimum allowed paint can capacity multiplier.</summary>
	internal const float MinCanCapacityMultiplier = 1f;
	/// <summary>Maximum allowed paint can capacity multiplier.</summary>
	internal const float MaxCanCapacityMultiplier = 100f;

	/// <summary>Default Spray Gun efficiency multiplier.</summary>
	internal const float DefaultSprayGunEfficiency = 6f;
	/// <summary>Minimum allowed Spray Gun efficiency multiplier.</summary>
	internal const float MinSprayGunEfficiency = 1f;
	/// <summary>Maximum allowed Spray Gun efficiency multiplier.</summary>
	internal const float MaxSprayGunEfficiency = 32f;

	private static ConfigEntry<float> _paintCanCapacityMultiplier;
	private static ConfigEntry<float> _sprayGunEfficiency;
	private static ConfigEntry<KeyCode> _singlePaintModifierKey;
	private static ConfigEntry<string> _stripePattern;

	private static string _cachedPatternRaw;
	private static bool[] _cachedPattern = SprayProtocolLogic.DefaultStripePattern;

	/// <summary>Binds all BepInEx configuration entries, sanitises out-of-range edits, and hooks live refresh callbacks.</summary>
	internal static void Initialize(ConfigFile config) {
		if (config == null) {
			return;
		}
		Dispose();

		_paintCanCapacityMultiplier = config.Bind(
			"Paint Cans",
			"CapacityMultiplier",
			DefaultCanCapacityMultiplier,
			new ConfigDescription(
				"Paint can capacity multiplier (5x = 100 hand sprays).",
				new AcceptableValueRange<float>(MinCanCapacityMultiplier, MaxCanCapacityMultiplier)
			)
		);

		_sprayGunEfficiency = config.Bind(
			"Spray Gun",
			"Efficiency",
			DefaultSprayGunEfficiency,
			new ConfigDescription(
				"Spray Gun efficiency over hand spraying (6x with 5x cans = 600 sprays).",
				new AcceptableValueRange<float>(MinSprayGunEfficiency, MaxSprayGunEfficiency)
			)
		);

		_singlePaintModifierKey = config.Bind(
			"Spray Gun",
			"SinglePaintModifierKey",
			KeyCode.LeftShift,
			new ConfigDescription("Hold to paint one segment instead of the whole network.")
		);

		_stripePattern = config.Bind(
			"Spray Gun",
			"StripePattern",
			"PPS",
			new ConfigDescription("Dual-can stripe pattern. P/1 = primary, S/2 = secondary (max 16 steps).")
		);

		ClampEntry(_paintCanCapacityMultiplier, GetCanCapacityMultiplier());
		ClampEntry(_sprayGunEfficiency, GetSprayGunEfficiency());

		_paintCanCapacityMultiplier.SettingChanged += OnCanCapacityChanged;
		_sprayGunEfficiency.SettingChanged += OnSprayGunEfficiencyChanged;
	}

	/// <summary>Unsubscribes configuration change handlers and releases bound entry references on shutdown.</summary>
	internal static void Dispose() {
		if (_paintCanCapacityMultiplier != null) {
			_paintCanCapacityMultiplier.SettingChanged -= OnCanCapacityChanged;
			_paintCanCapacityMultiplier = null;
		}
		if (_sprayGunEfficiency != null) {
			_sprayGunEfficiency.SettingChanged -= OnSprayGunEfficiencyChanged;
			_sprayGunEfficiency = null;
		}
		_singlePaintModifierKey = null;
		_stripePattern = null;
		_cachedPatternRaw = null;
		_cachedPattern = SprayProtocolLogic.DefaultStripePattern;
	}

	/// <summary>Returns the configured paint can capacity multiplier clamped to 1..100.</summary>
	internal static float GetCanCapacityMultiplier() =>
		SanitiseFloat(
			ConfigHelper.Read(_paintCanCapacityMultiplier, DefaultCanCapacityMultiplier),
			MinCanCapacityMultiplier,
			MaxCanCapacityMultiplier,
			DefaultCanCapacityMultiplier
		);

	/// <summary>Returns the configured Spray Gun efficiency multiplier clamped to 1..32.</summary>
	internal static float GetSprayGunEfficiency(float fallback = DefaultSprayGunEfficiency) =>
		SanitiseFloat(
			ConfigHelper.Read(_sprayGunEfficiency, fallback),
			MinSprayGunEfficiency,
			MaxSprayGunEfficiency,
			fallback
		);

	/// <summary>Returns the configured single-segment modifier key, falling back to <see cref="KeyCode.LeftShift"/> if invalid.</summary>
	internal static KeyCode GetSinglePaintModifierKey() {
		KeyCode key = ConfigHelper.Read(_singlePaintModifierKey, KeyCode.LeftShift);
		return Enum.IsDefined(typeof(KeyCode), key) ? key : KeyCode.LeftShift;
	}

	/// <summary>Returns <c>true</c> while the configured single-segment modifier key is held on a non-headless client.</summary>
	internal static bool IsSinglePaintModifierHeld() =>
		KeyLabelFormatter.IsKeyHeld(GetSinglePaintModifierKey());

	/// <summary>Returns the parsed stripe pattern from local config, cached until the raw string changes.</summary>
	internal static bool[] GetStripePattern() {
		string raw = ConfigHelper.Read(_stripePattern, "PPS");
		if (string.Equals(raw, _cachedPatternRaw, StringComparison.Ordinal)) {
			return _cachedPattern;
		}

		_cachedPatternRaw = raw;
		_cachedPattern = SprayProtocolLogic.ParseStripePattern(raw);
		return _cachedPattern;
	}

	/// <summary>Clamps <paramref name="value"/> to [<paramref name="min"/>, <paramref name="max"/>], replacing NaN/Infinity with <paramref name="fallback"/>.</summary>
	internal static float SanitiseFloat(float value, float min, float max, float fallback) =>
		ThingLifetime.SanitizeFloat(value, fallback, min, max);

	/// <summary>Writes back a sanitised float value when a config file contained an out-of-range or NaN entry.</summary>
	private static void ClampEntry(ConfigEntry<float> entry, float cleanValue) {
		if (!Mathf.Approximately(entry.Value, cleanValue) || float.IsNaN(entry.Value)) {
			entry.Value = cleanValue;
		}
	}

	/// <summary>Refreshes loaded paint can prefabs when the capacity multiplier config changes.</summary>
	private static void OnCanCapacityChanged(object sender, EventArgs e) => SprayGunPatches.RefreshSprayCans();

	/// <summary>Refreshes loaded Spray Gun prefabs when the efficiency multiplier config changes.</summary>
	private static void OnSprayGunEfficiencyChanged(object sender, EventArgs e) => SprayGunPatches.RefreshSprayGuns();
}
