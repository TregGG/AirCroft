using System.Collections.Generic;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Per-aircraft runtime handler instantiated from an AbilityDefinitionSO.
    /// Handles effective parameter calculation (with modifier hooks), server activation, and client VFX.
    /// </summary>
    public abstract class AbilityRuntimeBase
    {
        public AbilityDefinitionSO Definition { get; private set; }
        public AbilityContext Context { get; private set; }
        public AbilityRuntimeParams EffectiveParams;

        private readonly List<IAbilityModifier> _modifiers = new();

        public void Initialize(AbilityDefinitionSO definition, AbilityContext context)
        {
            Definition = definition;
            Context = context;
            RecalculateParams();
            OnInitialize();
        }

        public void AddModifier(IAbilityModifier modifier)
        {
            if (modifier == null || _modifiers.Contains(modifier))
                return;
            _modifiers.Add(modifier);
            RecalculateParams();
        }

        public void RemoveModifier(IAbilityModifier modifier)
        {
            if (modifier != null && _modifiers.Remove(modifier))
                RecalculateParams();
        }

        public void ClearModifiers()
        {
            _modifiers.Clear();
            RecalculateParams();
        }

        public void RecalculateParams()
        {
            if (Definition == null)
                return;

            EffectiveParams = Definition.BaseParams;
            for (int i = 0; i < _modifiers.Count; i++)
                _modifiers[i].ModifyParams(Context.Slot, ref EffectiveParams);
        }

        protected virtual void OnInitialize() { }

        public virtual bool CanActivateServer(uint currentTick, in AbilitySlotNetState netState) => true;

        /// <summary>
        /// Return a non-negative override (seconds) to customize cooldown on this activation,
        /// or -1 to use the default slot cooldown rules.
        /// </summary>
        public virtual float GetCooldownOverrideOnActivateServer(uint currentTick, in AbilitySlotNetState netState) => -1f;

        /// <summary>
        /// Return false when an Ultimate reactivation should not require/consume full UltCharge.
        /// </summary>
        public virtual bool ConsumesUltimateChargeOnActivateServer(uint currentTick, in AbilitySlotNetState netState) => true;

        public void ExecuteServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
        {
            OnServerActivate(currentTick, origin, direction);
            for (int i = 0; i < _modifiers.Count; i++)
                _modifiers[i].OnServerActivated(Context, Context.Slot);
        }

        public void ExecuteClientEffects(Vector3 origin, Vector3 direction)
        {
            OnClientPlayEffects(origin, direction);
            for (int i = 0; i < _modifiers.Count; i++)
                _modifiers[i].OnClientEffects(Context, Context.Slot, origin, direction);
        }

        protected abstract void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction);
        protected virtual void OnClientPlayEffects(Vector3 origin, Vector3 direction) { }
    }
}
