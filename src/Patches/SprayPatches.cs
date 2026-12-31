// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace SprayerMkII;

/// <summary>
/// Intercepts SprayGun actions on networked segments to paint the whole network,
/// applying the configured stripe pattern when a secondary paint can is loaded.
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
internal static class SprayPatches {
	private const float HissLoopStartRatio = 0.25f;
	private const float HissLoopEndRatio = 0.78f;

	private static SprayGun _activeSprayGun;

	/// <summary>Clears active local spray audio tracking on world unload or plugin shutdown.</summary>
	internal static void Reset() => _activeSprayGun = null;

	/// <summary>Updates the locally tracked spray gun used to loop continuous spray hiss audio.</summary>
	internal static void SetActiveSprayGun(SprayGun gun) => _activeSprayGun = gun;

	/// <summary>
	/// Loops the continuous spray hiss while a local whole-network paint action is in progress.
	/// </summary>
	internal static void TickSprayAudio() {
		if (PrefabRegistryHelper.IsHeadless || _activeSprayGun == null) {
			return;
		}
		var inv = InventoryManager.Instance;
		if (inv == null || inv.ActionCoroutine == null) {
			return;
		}

		if (InventoryManager.ActiveHandSlot?.Get() != _activeSprayGun) {
			_activeSprayGun = null;
			return;
		}

		// Loop the middle hiss section of the spray clip without repeating the initial click.
		var baseAudio = ComponentLookup.FindInSelfOrChildren<AudioSource>(inv.ActionSoundAudio, includeInactive: false);
		LoopHissAudioSource(baseAudio);
	}

	/// <summary>Intercepts SprayGun attacks on paintable network segments to run whole-network painting.</summary>
	[HarmonyPrefix]
	private static bool Prefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!NetworkPaintHelper.IsPaintable(__instance)) {
			return true;
		}

		var sprayGun = SprayAttackReader.GetSprayGun(attack);
		if (sprayGun == null) {
			return true;
		}

		bool isLocalPlayer = AttackInteractionHelper.IsLocalAttacker(attack);
		var remoteOptions = SprayerMkIINetwork.CurrentRemoteSprayOptions;
		if (IsSingleSegmentMode(remoteOptions, isLocalPlayer)
			|| !NetworkPaintHelper.TryGetNetworkSegments(__instance, out var networkSegments)) {
			ClearActiveSprayGunIfLocal(isLocalPlayer);
			return true;
		}

		bool[] pattern = ResolveStripePattern(remoteOptions);
		__result = NetworkSprayExecutor.Execute(sprayGun, __instance, networkSegments, pattern, doAction, isLocalPlayer);
		return false;
	}

	/// <summary>Returns <c>true</c> when the spray request should paint only a single segment.</summary>
	private static bool IsSingleSegmentMode(SprayerMkIINetwork.SprayAttackOptions remoteOptions, bool isLocalPlayer) =>
		SprayerMkIINetwork.IsProcessingRemoteAttack
			? remoteOptions?.SingleSegment ?? false
			: isLocalPlayer && SprayerMkIIConfig.IsSinglePaintModifierHeld();

	/// <summary>Resolves the active stripe pattern without allowing host config to bleed onto remote attacks.</summary>
	private static bool[] ResolveStripePattern(SprayerMkIINetwork.SprayAttackOptions remoteOptions) =>
		SprayerMkIINetwork.IsProcessingRemoteAttack
			? remoteOptions?.StripePattern ?? SprayProtocolLogic.DefaultStripePattern
			: SprayerMkIIConfig.GetStripePattern();

	/// <summary>Clears tracked local spray audio state when the current action belongs to the local player.</summary>
	private static void ClearActiveSprayGunIfLocal(bool isLocalPlayer) {
		if (isLocalPlayer) {
			_activeSprayGun = null;
		}
	}

	/// <summary>Loops the middle hiss window of <paramref name="baseAudio"/> without replaying the initial click.</summary>
	private static void LoopHissAudioSource(AudioSource baseAudio) {
		if (baseAudio == null || baseAudio.clip == null || baseAudio.clip.length <= 0.2f) {
			return;
		}

		baseAudio.loop = true;
		float loopEnd = baseAudio.clip.length * HissLoopEndRatio;
		if (baseAudio.time >= loopEnd) {
			baseAudio.time = baseAudio.clip.length * HissLoopStartRatio;
		}
		if (!baseAudio.isPlaying) {
			baseAudio.Play();
		}
	}
}

/// <summary>
/// Extracts the <see cref="SprayGun"/> from a non-ref <see cref="Attack"/> struct outside the Harmony patch class
/// so reads stay clean of Harmony003 warnings.
/// </summary>
internal static class SprayAttackReader {
	/// <summary>Returns the spray gun that made the attack, or <c>null</c> when the source is anything else.</summary>
	internal static SprayGun GetSprayGun(Attack attack) =>
		attack.SourceItem is SprayGun gun && gun != null ? gun : null;
}
