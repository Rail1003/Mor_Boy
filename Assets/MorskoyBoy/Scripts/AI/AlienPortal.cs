using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace MorskoyBoy
{
    /// <summary>
    /// Портал, из которого выходит пришелец: вертикальное кольцо над водой, обращённое к флоту.
    /// Картинка — зацикленное видео Magic Portal Loop (CGHEVEN, бесплатная лицензия) из Resources/Fx,
    /// снятое на чёрном и сложенное со сценой. Одно видео на клип проигрывается для всех порталов сразу.
    /// Портал раскрывается, держится, пока корабль выходит, и схлопывается; свет портала ложится на воду.
    /// </summary>
    public class AlienPortal : MonoBehaviour
    {
        static readonly Dictionary<string, VideoPlayer> players = new Dictionary<string, VideoPlayer>();
        static Shader shader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { players.Clear(); shader = null; }

        Transform quad;
        Material mat;
        Light glow;
        Vector3 fullScale;
        Color tint;
        float openTime, holdTime, closeTime, t;

        /// <param name="facing">Куда смотрит портал (на флот).</param>
        /// <param name="size">Диаметр кольца, м.</param>
        /// <param name="clip">Видео в Resources/Fx; нет его — портала нет, корабль просто выходит из вспышки.</param>
        public static AlienPortal Spawn(Vector3 center, Vector3 facing, float size, string clip, Color tint,
                                        float openTime, float holdTime, float closeTime)
        {
            RenderTexture video = Video(clip);
            if (shader == null) shader = Resources.Load<Shader>("Fx/PortalAdditive");
            if (video == null || shader == null)
            {
                Vfx.Flash(center, size, tint);
                return null;
            }

            var go = new GameObject("AlienPortal");
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(facing));
            var p = go.AddComponent<AlienPortal>();
            p.mat = new Material(shader);
            p.mat.mainTexture = video;
            p.tint = tint;
            // Кольцо в кадре занимает примерно половину высоты — квад вдвое больше кольца.
            float aspect = video.width / (float)Mathf.Max(1, video.height);
            p.fullScale = new Vector3(size * 2f * aspect, size * 2f, 1f);
            p.quad = Vfx.Prim(PrimitiveType.Quad, "Ring", go.transform, Vector3.zero, Vector3.zero, p.mat).transform;
            p.openTime = openTime;
            p.holdTime = holdTime;
            p.closeTime = closeTime;

            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = Vector3.forward * size * 0.3f;
            p.glow = lightGo.AddComponent<Light>();
            p.glow.type = LightType.Point;
            p.glow.color = tint;
            p.glow.range = size * 3f;
            p.glow.intensity = 0f;

            Sfx.PlayAt(Sfx.Charge, center, 1f);
            return p;
        }

        /// <summary>Видео клипа, общее для всех порталов: VideoPlayer пишет кадры в RenderTexture.</summary>
        static RenderTexture Video(string clipName)
        {
            VideoPlayer vp;
            if (players.TryGetValue(clipName, out vp) && vp != null) return vp.targetTexture;

            var clip = Resources.Load<VideoClip>("Fx/" + clipName);
            if (clip == null) return null;
            var go = new GameObject("PortalVideo " + clipName);
            if (World.Root != null) go.transform.SetParent(World.Root, false);
            vp = go.AddComponent<VideoPlayer>();
            vp.clip = clip;
            vp.isLooping = true;
            vp.playOnAwake = false;
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = new RenderTexture((int)clip.width, (int)clip.height, 0);
            vp.Play();
            players[clipName] = vp;
            return vp.targetTexture;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k;
            if (t < openTime) k = Mathf.SmoothStep(0f, 1f, t / openTime);
            else if (t < openTime + holdTime) k = 1f;
            else k = 1f - Mathf.SmoothStep(0f, 1f, (t - openTime - holdTime) / closeTime);

            // Раскрытие — из точки, с лёгким вращением, как воронка.
            quad.localScale = fullScale * k;
            quad.localRotation = Quaternion.Euler(0f, 0f, t * 12f);
            Color c = tint;
            c.a = Mathf.Lerp(0.3f, 1.6f, k);
            mat.color = c;
            glow.intensity = 6f * k;

            if (t >= openTime + holdTime + closeTime) Destroy(gameObject);
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }
}
