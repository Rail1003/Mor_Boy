using UnityEngine;

namespace MorskoyBoy
{
    public class PanelLight : MonoBehaviour
    {
        public float period = 1.2f;
        [Range(0f, 1f)] public float duty = 0.5f;
        public float phase;

        Renderer r;

        void Awake() { r = GetComponent<Renderer>(); }

        void Update()
        {
            if (r == null || period <= 0f) return;
            r.enabled = Mathf.Repeat(Time.unscaledTime / period + phase, 1f) < duty;
        }
    }
}
