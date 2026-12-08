using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>红色“RESET”按钮：抓一下（或用射线选中）就把雪球和装饰放回原位。</summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class SnowmanResetButton : MonoBehaviour
    {
        public SnowmanBuilder builder;

        XRSimpleInteractable m_Button;

        void Awake()     => m_Button = GetComponent<XRSimpleInteractable>();
        void OnEnable()  => m_Button.selectEntered.AddListener(OnPressed);
        void OnDisable() => m_Button.selectEntered.RemoveListener(OnPressed);

        void OnPressed(SelectEnterEventArgs args)
        {
            if (builder == null) return;
            builder.ResetStation();
            SnowballSfx.PlayAt(SnowmanSfx.Pop, transform.position, 0.7f, 0.8f, 0.4f, 15f);
        }
    }
}
