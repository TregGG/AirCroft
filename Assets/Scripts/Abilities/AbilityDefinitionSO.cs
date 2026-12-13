using System.Collections.Generic;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Abstract base asset for all aircraft weapons and abilities.
    /// Subclass this to implement new weapons/abilities and drag-and-drop assets into any aircraft slot.
    /// </summary>
    public abstract class AbilityDefinitionSO : ScriptableObject
    {
        [Header("Identity & Slot")]
        [Tooltip("Unique ID used for network replication and card slot-swaps. Defaults to asset name if blank.")]
        [SerializeField] private string _abilityId;
        [SerializeField] private string _displayName = "Ability";
        [TextArea(2, 3)]
        [SerializeField] private string _description;
        [SerializeField] private Sprite _icon;

        [SerializeField] private bool _restrictToPreferredSlot = false;
        [SerializeField] private AbilitySlotType _preferredSlot = AbilitySlotType.BasicFire;

        [Header("Trigger, Hardpoint & Resource")]
        [SerializeField] private AbilityInputMode _inputMode = AbilityInputMode.Press;
        [SerializeField] private AbilityResourceMode _resourceMode = AbilityResourceMode.Cooldown;
        [SerializeField] private AbilityHardpointType _hardpointType = AbilityHardpointType.Muzzle;
        [SerializeField] private AbilityAimMode _aimMode = AbilityAimMode.NoseForward;

        [Header("Base Parameters")]
        [SerializeField] private AbilityRuntimeParams _baseParams = AbilityRuntimeParams.Default;

        public string AbilityId => string.IsNullOrWhiteSpace(_abilityId) ? name : _abilityId.Trim();
        public string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? name : _displayName;
        public string Description => _description;
        public Sprite Icon => _icon;
        public bool RestrictToPreferredSlot => _restrictToPreferredSlot;
        public AbilitySlotType PreferredSlot => _preferredSlot;
        public AbilityInputMode InputMode => _inputMode;
        public AbilityResourceMode ResourceMode => _resourceMode;
        public AbilityHardpointType HardpointType => _hardpointType;
        public AbilityAimMode AimMode => _aimMode;
        public AbilityRuntimeParams BaseParams => _baseParams;
        public virtual bool UsesTargetRange => false;
        public virtual bool RequiresRadarLock => false;

        public bool IsCompatibleWith(AbilitySlotType slot)
        {
            return !_restrictToPreferredSlot || _preferredSlot == slot;
        }

        public void SetAimMode(AbilityAimMode mode) => _aimMode = mode;

        public void ConfigureBaseMetadata(
            string abilityId,
            string displayName,
            AbilitySlotType preferredSlot,
            bool restrictSlot,
            AbilityInputMode inputMode,
            AbilityResourceMode resourceMode,
            AbilityHardpointType hardpointType,
            AbilityRuntimeParams baseParams)
        {
            _abilityId = abilityId;
            _displayName = displayName;
            _preferredSlot = preferredSlot;
            _restrictToPreferredSlot = restrictSlot;
            _inputMode = inputMode;
            _resourceMode = resourceMode;
            _hardpointType = hardpointType;
            _baseParams = baseParams;
        }

        /// <summary>
        /// Populates concise, accurate telemetry stat chips (damage, range, radius, duration, cooldown, etc.)
        /// for the Cyberdeck Hangar Lobby and Pause Menu inspectors.
        /// </summary>
        public virtual void FillTelemetryChips(List<string> chips)
        {
            if (chips == null)
                return;

            chips.Clear();
            AbilityRuntimeParams p = _baseParams;
            if (p.Damage > 0.1f)
                chips.Add($"DMG {Mathf.RoundToInt(p.Damage)}");
            if (UsesTargetRange && p.Range > 1f)
                chips.Add($"RNG {Mathf.RoundToInt(p.Range)}M");
            if (p.DurationSeconds > 0.1f && p.Damage <= 0.1f)
                chips.Add($"DUR {p.DurationSeconds:0.#}S");
            chips.Add(FormatResourceChip());
        }

        protected string FormatResourceChip()
        {
            AbilityRuntimeParams p = _baseParams;
            if (_resourceMode == AbilityResourceMode.UltimateCharge)
                return "ULT 100%";
            if (_resourceMode == AbilityResourceMode.Charges && p.MaxCharges > 1)
                return $"{p.MaxCharges}X / {p.ChargeRegenSeconds:0.#}S";
            if (_resourceMode == AbilityResourceMode.Heat)
                return "HEAT";
            if (p.CooldownSeconds > 0.05f)
                return $"CD {p.CooldownSeconds:0.#}S";
            return "ACTIVE";
        }

        /// <summary>
        /// Creates the runtime handler instance for this ability on a specific aircraft slot.
        /// </summary>
        public abstract AbilityRuntimeBase CreateRuntime();
    }
}
