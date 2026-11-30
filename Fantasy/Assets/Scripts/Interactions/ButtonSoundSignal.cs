using UnityEngine;

[RequireComponent(typeof(ButtonInteractable))]
public class ButtonSoundSignal : MonoBehaviour
{
    [Header("Signal")]
    [SerializeField] private FakeSoundEmitter emitter;

    private ButtonInteractable button;

    private void Reset()
    {
        emitter = GetComponent<FakeSoundEmitter>();
    }

    private void Awake()
    {
        button = GetComponent<ButtonInteractable>();

        if (emitter == null)
            emitter = GetComponent<FakeSoundEmitter>();
    }

    private void OnEnable()
    {
        button.OnPressedChanged += HandlePressedChanged;
    }

    private void OnDisable()
    {
        button.OnPressedChanged -= HandlePressedChanged;
    }

    private void HandlePressedChanged(ButtonInteractable source)
    {
        if (!source.IsPressed) return;

        if (emitter == null)
        {
            return;
        }

        emitter.EmitSound();
    }
}
