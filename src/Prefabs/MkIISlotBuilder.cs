// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SprayerMkII;

/// <summary>
/// Configures the side-by-side Primary Paint and Secondary Paint bays and their
/// <see cref="Interactable"/> drag targets on the <c>ItemSprayGunMkII</c> prefab.
/// </summary>
internal static class MkIISlotBuilder {
	// Twin paint can bay mount transforms (in metres) relative to the SprayGun root.
	private static readonly Vector3 PrimaryBayPos = new(-0.1623f, -0.0292f, -0.0928f);
	private static readonly Quaternion PrimaryBayRot = new(0.0064f, 0.9181f, 0.396f, 0.0147f);
	private static readonly Vector3 SecondaryBayPos = new(-0.1623f, -0.0292f, 0.0928f);
	private static readonly Quaternion SecondaryBayRot = new(-0.396f, 0f, 0f, 0.9182f);

	/// <summary>Configures the side-by-side Primary Paint and Secondary Paint bays and their Slot interactables.</summary>
	internal static void SetupTwinSlots(SprayGun mk2) {
		if (mk2.Slots == null || mk2.Slots.Count == 0) {
			SprayerMkIIPlugin.Log.LogWarning("Cloned SprayGun has no slots to configure.");
			return;
		}

		var primary = mk2.Slots[0];
		var slot1Interactable = FindSlot1Interactable(mk2);
		var primaryCol = ConfigurePrimarySlot(mk2, primary, slot1Interactable);

		TrimExtraSlots(mk2);

		var secondary = BuildSecondarySlot(mk2, primary, primaryCol);
		RegisterSecondaryInteractable(mk2, secondary, slot1Interactable);
		mk2.Slots.Add(secondary);
	}

	/// <summary>Finds the cloned <see cref="InteractableType.Slot1"/> interactable on <paramref name="mk2"/>, if any.</summary>
	private static Interactable FindSlot1Interactable(SprayGun mk2) {
		if (mk2.Interactables == null) {
			return null;
		}

		foreach (var item in mk2.Interactables) {
			if (item != null && item.Action == InteractableType.Slot1) {
				return item;
			}
		}

		return null;
	}

	/// <summary>Reconfigures slot 0 as the Primary Paint bay and binds its collider and interactable.</summary>
	private static BoxCollider ConfigurePrimarySlot(SprayGun mk2, Slot primary, Interactable slot1Interactable) {
		primary.Parent = mk2;
		primary.StringKey = SprayGunPatches.PrimarySlotKey;
		primary.StringHash = Animator.StringToHash(SprayGunPatches.PrimarySlotKey);
		primary.Location = CreateMount(mk2.transform, "SlotLocation_Primary", PrimaryBayPos, PrimaryBayRot);
		primary.HidesOccupant = false;
		primary.OccupantCastsShadows = true;
		primary.Action = InteractableType.Slot1;
		primary._index = 0;

		var primaryCol = CreateSlotCollider(primary.Location, primary.Collider, "SlotCollider_Primary");
		if (primary.Collider != null && primary.Collider != primaryCol && primary.Collider.gameObject != mk2.gameObject) {
			Object.DestroyImmediate(primary.Collider.gameObject);
		}

		primary.Collider = primaryCol;
		if (slot1Interactable != null) {
			slot1Interactable.StringKey = SprayGunPatches.PrimarySlotKey;
			slot1Interactable.StringHash = Animator.StringToHash(SprayGunPatches.PrimarySlotKey);
			slot1Interactable.Collider = primaryCol;
			slot1Interactable.Slot = primary;
			slot1Interactable.CacheBounds();
			primary.Interactable = slot1Interactable;
		}

		return primaryCol;
	}

	/// <summary>Removes any extra slots beyond the primary slot before appending the secondary bay.</summary>
	private static void TrimExtraSlots(SprayGun mk2) {
		while (mk2.Slots.Count > 1) {
			mk2.Slots.RemoveAt(mk2.Slots.Count - 1);
		}
	}

	/// <summary>Constructs the Secondary Paint slot cloning compatibility settings from <paramref name="primary"/>.</summary>
	private static Slot BuildSecondarySlot(SprayGun mk2, Slot primary, BoxCollider primaryCol) {
		var secondaryLoc = CreateMount(mk2.transform, "SlotLocation_Secondary", SecondaryBayPos, SecondaryBayRot);
		var secondaryCol = CreateSlotCollider(secondaryLoc, primaryCol, "SlotCollider_Secondary");

		return new Slot {
			StringKey = SprayGunPatches.SecondarySlotKey,
			StringHash = Animator.StringToHash(SprayGunPatches.SecondarySlotKey),
			Type = primary.Type,
			SpecificTypePrefabHashes = (int[])primary.SpecificTypePrefabHashes?.Clone(),
			Location = secondaryLoc,
			Parent = mk2,
			EntityControlMode = primary.EntityControlMode,
			UseInternalAtmosphere = primary.UseInternalAtmosphere,
			RealWorldScale = primary.RealWorldScale,
			ScaleMultiplier = primary.ScaleMultiplier,
			OccupantCastsShadows = true,
			HidesOccupant = false,
			IsHiddenInSeat = primary.IsHiddenInSeat,
			IsInteractable = primary.IsInteractable,
			IsSwappable = primary.IsSwappable,
			AllowDragging = primary.AllowDragging,
			IsLocked = false,
			Action = InteractableType.Slot2,
			Collider = secondaryCol,
			Size = primary.Size,
			_index = 1
		};
	}

	/// <summary>
	/// Registers a matching <see cref="InteractableType.Slot2"/> interactable for in-world dragging.
	/// <c>ParentInteractableIndex</c> must stay -1 (C# default 0 parents it under <c>Interactables[0]</c>)
	/// and <see cref="Interactable.CacheBounds"/> must be called.
	/// </summary>
	private static void RegisterSecondaryInteractable(SprayGun mk2, Slot secondary, Interactable template) {
		if (mk2.Interactables == null) {
			return;
		}

		var fallbackBounds = new Bounds(Vector3.zero, secondary.Collider.size);
		var secondaryInteractable = new Interactable {
			StringKey = SprayGunPatches.SecondarySlotKey,
			StringHash = Animator.StringToHash(SprayGunPatches.SecondarySlotKey),
			Parent = mk2,
			Collider = secondary.Collider,
			Action = InteractableType.Slot2,
			Slot = secondary,
			_index = mk2.Interactables.Count
		};
		CopyInteractableDefaults(secondaryInteractable, template, fallbackBounds);
		secondaryInteractable.CacheBounds();

		secondary.Interactable = secondaryInteractable;
		mk2.Interactables.Add(secondaryInteractable);
	}

	/// <summary>Copies optional interaction metadata from <paramref name="template"/> with safe fallbacks.</summary>
	private static void CopyInteractableDefaults(Interactable target, Interactable template, Bounds fallbackBounds) {
		if (template == null) {
			target.ParentInteractableIndex = -1;
			target.ActionName = string.Empty;
			target.Layer = 0;
			target.CanKeyInteract = true;
			target.KeyMap = string.Empty;
			target.JoinInProgressSync = false;
			target.Bounds = fallbackBounds;
			target.OriginalBounds = fallbackBounds;
			return;
		}

		target.FakeCollider = template.FakeCollider;
		target.ParentInteractableIndex = template.ParentInteractableIndex;
		target.ActionName = template.ActionName;
		target.Layer = template.Layer;
		target.CanKeyInteract = template.CanKeyInteract;
		target.KeyMap = template.KeyMap;
		target.JoinInProgressSync = template.JoinInProgressSync;
		target.Bounds = template.Bounds;
		target.OriginalBounds = template.OriginalBounds;
	}

	/// <summary>Creates a slot trigger collider under <paramref name="mount"/> sized from <paramref name="template"/>.</summary>
	private static BoxCollider CreateSlotCollider(Transform mount, BoxCollider template, string name) {
		var targetLayer = template != null ? template.gameObject.layer : mount.gameObject.layer;
		var go = new GameObject(name) { layer = targetLayer };
		go.transform.SetParent(mount, false);
		var box = go.AddComponent<BoxCollider>();
		box.isTrigger = template != null && template.isTrigger;
		box.center = Vector3.zero;
		box.size = template != null ? template.size : new Vector3(0.10f, 0.24f, 0.10f);
		return box;
	}

	/// <summary>Creates a child mount transform at a local position and rotation under <paramref name="parent"/>.</summary>
	private static Transform CreateMount(Transform parent, string name, Vector3 pos, Quaternion rot) {
		var mount = new GameObject(name).transform;
		mount.SetParent(parent, false);
		mount.localPosition = pos;
		mount.localRotation = rot;
		return mount;
	}
}
