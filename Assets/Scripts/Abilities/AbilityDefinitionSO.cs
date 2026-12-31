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

        /// <summary>Unified DAMAGE telemetry score for comparison bars (0 for non-damaging utilities).</summary>
        public virtual float TelemetryDamageScore => _baseParams.Damage > 0.1f ? _baseParams.Damage : 0f;

        /// <summary>Unified DAMAGE bar value text (e.g. "45x2", "85", "0").</summary>
        public virtual string TelemetryDamageLabel => _baseParams.Damage > 0.1f ? Mathf.RoundToInt(_baseParams.Damage).ToString() : "0";

        /// <summary>Unified RANGE telemetry value in meters for comparison bars (0 for self-cast abilities).</summary>
        public virtual float TelemetryRangeMeters => (UsesTargetRange && _baseParams.Range > 1f) ? _baseParams.Range : 0f;

        /// <summary>Unified RANGE bar value text (e.g. "950M", "SELF").</summary>
        public virtual string TelemetryRangeLabel => TelemetryRangeMeters > 1f ? $"{Mathf.RoundToInt(TelemetryRangeMeters)}M" : "SELF";

        /// <summary>Compact top-right headline stat for ability cards (DMG / RNG / SELF).</summary>
        public string TelemetryHeadlineStat
        {
            get
            {
                if (TelemetryDamageScore > 0.1f)
                    return $"DMG {TelemetryDamageLabel}";
                if (TelemetryRangeMeters > 1f)
                    return $"RNG {TelemetryRangeLabel}";
                return "SELF";
            }
        }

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
        /// Populates 2 concise, unique telemetry stat chips (excluding DAMAGE and RANGE which live in the common bars)
        /// for the Cyberdeck Hangar Lobby and Pause Menu cards and inspectors.
        /// </summary>
        public virtual void FillTelemetryChips(List<string> chips)
        {
            if (chips == null)
                return;

            chips.Clear();
            AbilityRuntimeParams p = _baseParams;
            if (p.DurationSeconds > 0.1f)
                chips.Add($"DUR {p.DurationSeconds:0.#}S");
            else if (p.BlastRadius > 1f)
                chips.Add($"BLAST {Mathf.RoundToInt(p.BlastRadius)}M");
            else
                chips.Add("TACTICAL");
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
