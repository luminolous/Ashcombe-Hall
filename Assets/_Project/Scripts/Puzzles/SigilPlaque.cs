using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>One of the seven floor plaques of the ritual circle. Pressing it hands it to its <see cref="SigilCircle"/>.</summary>
    public class SigilPlaque : MonoBehaviour, IInteractable
    {
        public string sigil = "Candle";
        [Tooltip("Visual that sinks and glows when pressed.")]
        public Transform plate;
        public Renderer glow;
        [Tooltip("Optional 3D brass relief symbol on the plate; blazes molten gold when pressed.")]
        public Renderer symbolRenderer;
        public Color glowColor = new Color(0.85f, 0.04f, 0.02f);
        public Color symbolGlowColor = new Color(1.0f, 0.58f, 0.12f);
        public float sinkDepth = 0.03f;

        public SigilCircle Circle { get; set; }
        public bool Pressed { get; private set; }

        public string Prompt => $"Press the sigil of the {sigil.ToLowerInvariant()}";

        Vector3 m_PlateRest;
        MaterialPropertyBlock m_Block;
        MaterialPropertyBlock m_SymBlock;

        void Awake()
        {
            if (plate != null) m_PlateRest = plate.localPosition;
            m_Block = new MaterialPropertyBlock();
            m_SymBlock = new MaterialPropertyBlock();
            SetPressed(false);
        }

        public bool CanInteract(GameObject interactor) => Circle != null && !Pressed && !Circle.Solved;

        public void Interact(GameObject interactor)
        {
            if (CanInteract(interactor)) Circle.Press(this);
        }

        public void SetPressed(bool pressed)
        {
            Pressed = pressed;
            if (m_Block == null) m_Block = new MaterialPropertyBlock();
            if (m_SymBlock == null) m_SymBlock = new MaterialPropertyBlock();

            if (plate != null) plate.localPosition = m_PlateRest - (pressed ? Vector3.up * sinkDepth : Vector3.zero);
            if (glow != null)
            {
                glow.GetPropertyBlock(m_Block);
                m_Block.SetColor("_EmissionColor", pressed ? glowColor * 2.4f : Color.black);
                glow.SetPropertyBlock(m_Block);
            }
            if (symbolRenderer != null)
            {
                symbolRenderer.GetPropertyBlock(m_SymBlock);
                m_SymBlock.SetColor("_EmissionColor", pressed ? symbolGlowColor * 3.2f : new Color(0.08f, 0.045f, 0.01f));
                symbolRenderer.SetPropertyBlock(m_SymBlock);
            }
        }
    }
}
