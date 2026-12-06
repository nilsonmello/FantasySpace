using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(ShadowCaster2D))]
[RequireComponent(typeof(Collider2D))]
public class ShadowSourceToCollider : MonoBehaviour
{
    [SerializeField] private bool applyOnAwake = true;

    private void Awake()
    {
        if (applyOnAwake) Apply();
    }

    public void Apply()
    {
        var caster = GetComponent<ShadowCaster2D>();
        var col = GetComponent<Collider2D>();

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type casterType = typeof(ShadowCaster2D);

        FieldInfo componentField = casterType.GetField("m_ShadowShape2DComponent", flags);
        FieldInfo providerField = casterType.GetField("m_ShadowShape2DProvider", flags);

        if (componentField == null || providerField == null)
        {
            return;
        }

        Type providerType = casterType.Assembly.GetTypes()
            .FirstOrDefault(t => t.Name == "ShadowShape2DProvider_Collider2D");

        if (providerType == null)
        {
            return;
        }

        componentField.SetValue(caster, col);
        providerField.SetValue(caster, Activator.CreateInstance(providerType));

        caster.enabled = false;
        caster.enabled = true;
    }
}