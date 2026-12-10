using AirCroft.Abilities;
using UnityEditor;
using UnityEngine;

namespace AirCroft.Editor
{
    /// <summary>
    /// Central Ability Database window displaying all registered AbilityDefinitionSO assets
    /// so cooldowns, durations (EMP hold, boosts), speeds, and damage values can be tuned in one place.
    /// </summary>
    public class AbilityDatabaseWindow : EditorWindow
    {
        private const string RegistryPath = "Assets/Settings/Abilities/AbilityRegistry.asset";

        private AbilityRegistrySO _registry;
        private Vector2 _scroll;
        private int _slotFilter = -1; // -1 = All

        [MenuItem("AirCroft/Ability Database")]
        public static void Open()
        {
            AbilityDatabaseWindow window = GetWindow<AbilityDatabaseWindow>("Ability Database");
            window.minSize = new Vector2(540f, 420f);
            window.Show();
        }

        private void OnEnable()
        {
            if (_registry == null)
                _registry = AssetDatabase.LoadAssetAtPath<AbilityRegistrySO>(RegistryPath);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                _registry = (AbilityRegistrySO)EditorGUILayout.ObjectField("Ability Database", _registry, typeof(AbilityRegistrySO), false);
                if (GUILayout.Button("Reload", GUILayout.Width(64)))
                    _registry = AssetDatabase.LoadAssetAtPath<AbilityRegistrySO>(RegistryPath);
            }

            if (_registry == null)
            {
                EditorGUILayout.HelpBox("Assign an AbilityRegistrySO asset or run AirCroft/Build Step 1 Scene & Prefab.", MessageType.Info);
                return;
            }

            string[] filterLabels = { "All", "Basic (LMB)", "Secondary (RMB)", "Tactical (Space)", "Ultimate (E)" };
            int selected = _slotFilter + 1;
            int next = GUILayout.Toolbar(selected, filterLabels);
            _slotFilter = next - 1;

            EditorGUILayout.Space(6);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            var abilities = _registry.Abilities;
            for (int i = 0; i < abilities.Count; i++)
            {
                AbilityDefinitionSO def = abilities[i];
                if (def == null) continue;
                if (_slotFilter >= 0 && (int)def.PreferredSlot != _slotFilter) continue;

                DrawAbilityCard(def);
                EditorGUILayout.Space(4);
            }

            EditorGUILayout.EndScrollView();
        }

        private static void DrawAbilityCard(AbilityDefinitionSO def)
        {
            SerializedObject so = new SerializedObject(def);
            so.Update();

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{def.DisplayName}  [{def.AbilityId}]", EditorStyles.boldLabel);
                    if (GUILayout.Button("Ping Asset", GUILayout.Width(80)))
                    {
                        Selection.activeObject = def;
                        EditorGUIUtility.PingObject(def);
                    }
                }

                EditorGUILayout.PropertyField(so.FindProperty("_displayName"));
                EditorGUILayout.PropertyField(so.FindProperty("_preferredSlot"));
                EditorGUILayout.PropertyField(so.FindProperty("_resourceMode"));
                EditorGUILayout.PropertyField(so.FindProperty("_inputMode"));
                EditorGUILayout.PropertyField(so.FindProperty("_aimMode"));

                SerializedProperty baseParams = so.FindProperty("_baseParams");
                if (baseParams != null)
                {
                    EditorGUI.indentLevel++;
                    DrawParam(baseParams, "CooldownSeconds");
                    DrawParam(baseParams, "MaxCharges");
                    DrawParam(baseParams, "ChargeRegenSeconds");
                    DrawParam(baseParams, "Damage");
                    DrawParam(baseParams, "ProjectileSpeed");
                    DrawParam(baseParams, "Range");
                    DrawParam(baseParams, "BlastRadius");
                    DrawParam(baseParams, "DurationSeconds", "Duration / EMP Hold (s)");
                    if (def.ResourceMode == AbilityResourceMode.Heat)
                    {
                        DrawParam(baseParams, "HeatPerUse");
                        DrawParam(baseParams, "HeatCoolRate");
                        DrawParam(baseParams, "OverheatPenaltySeconds");
                    }
                    if (def.ResourceMode == AbilityResourceMode.UltimateCharge)
                    {
                        DrawParam(baseParams, "UltCost");
                        DrawParam(baseParams, "UltPassivePerSecond");
                    }
                    EditorGUI.indentLevel--;
                }

                // Draw type-specific tuning fields (homing turn rate, shock stun multipliers, etc.).
                SerializedProperty prop = so.GetIterator();
                bool enterChildren = true;
                while (prop.NextVisible(enterChildren))
                {
                    enterChildren = false;
                    string n = prop.name;
                    if (n == "m_Script" || n == "_abilityId" || n == "_displayName" || n == "_description"
                        || n == "_icon" || n == "_restrictToPreferredSlot" || n == "_preferredSlot"
                        || n == "_inputMode" || n == "_resourceMode" || n == "_hardpointType"
                        || n == "_aimMode" || n == "_baseParams")
                        continue;

                    EditorGUILayout.PropertyField(prop, true);
                }

                if (so.ApplyModifiedProperties())
                    EditorUtility.SetDirty(def);
            }
        }

        private static void DrawParam(SerializedProperty parent, string childName, string labelOverride = null)
        {
            SerializedProperty child = parent.FindPropertyRelative(childName);
            if (child == null) return;
            if (string.IsNullOrEmpty(labelOverride))
                EditorGUILayout.PropertyField(child);
            else
                EditorGUILayout.PropertyField(child, new GUIContent(labelOverride));
        }
    }
}
