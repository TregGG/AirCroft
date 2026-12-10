using System.Collections.Generic;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Lookup registry of all AbilityDefinitionSO assets so server-authoritative runtime slot swaps
    /// replicate cleanly across clients using compact AbilityId strings.
    /// </summary>
    [CreateAssetMenu(fileName = "AbilityRegistry", menuName = "AirCroft/Ability Registry")]
    public class AbilityRegistrySO : ScriptableObject
    {
        [SerializeField] private List<AbilityDefinitionSO> _abilities = new();

        private Dictionary<string, AbilityDefinitionSO> _lookup;

        public IReadOnlyList<AbilityDefinitionSO> Abilities => _abilities;

        public void SetAbilities(IEnumerable<AbilityDefinitionSO> abilities)
        {
            _abilities.Clear();
            if (abilities != null)
            {
                foreach (AbilityDefinitionSO a in abilities)
                {
                    if (a != null && !_abilities.Contains(a))
                        _abilities.Add(a);
                }
            }
            RebuildLookup();
        }

        public bool TryGetAbility(string abilityId, out AbilityDefinitionSO definition)
        {
            if (string.IsNullOrEmpty(abilityId))
            {
                definition = null;
                return false;
            }

            if (_lookup == null)
                RebuildLookup();

            return _lookup.TryGetValue(abilityId, out definition);
        }

        public void FillAbilitiesForSlot(AbilitySlotType slot, List<AbilityDefinitionSO> results)
        {
            if (results == null)
                return;

            results.Clear();
            for (int i = 0; i < _abilities.Count; i++)
            {
                AbilityDefinitionSO def = _abilities[i];
                if (def != null && def.PreferredSlot == slot && def.IsCompatibleWith(slot))
                    results.Add(def);
            }
        }

        private void OnEnable() => RebuildLookup();

        private void RebuildLookup()
        {
            _lookup = new Dictionary<string, AbilityDefinitionSO>();
            for (int i = 0; i < _abilities.Count; i++)
            {
                AbilityDefinitionSO def = _abilities[i];
                if (def != null && !string.IsNullOrEmpty(def.AbilityId))
                    _lookup[def.AbilityId] = def;
            }
        }
    }
}
