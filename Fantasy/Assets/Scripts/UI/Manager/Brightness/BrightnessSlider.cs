using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Slider))]
public class BrightnessSlider : MonoBehaviour
{
    private Slider slider;

    private void Awake()
    {
        slider = GetComponent<Slider>();
    }

    private void OnEnable()
    {
        if (BrightnessSettings.HasSavedValue)
        {
            float saved = Mathf.Clamp(BrightnessSettings.Intensity, slider.minValue, slider.maxValue);
            slider.SetValueWithoutNotify(saved);
        }

        slider.onValueChanged.AddListener(OnValueChanged);
    }

    private void OnDisable()
    {
        slider.onValueChanged.RemoveListener(OnValueChanged);

        BrightnessSettings.Save();
    }

    private void OnValueChanged(float value)
    {
        BrightnessSettings.Set(value);
    }
}