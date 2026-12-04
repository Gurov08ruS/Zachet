using UnityEngine;

namespace Zachet.Menu
{
    public sealed class MenuAudio : MonoBehaviour
    {
        AudioSource effects;
        AudioSource background;
        AudioClip click;
        AudioClip hover;
        AudioClip fallbackAmbience;
        public void Initialize(MenuCatalog catalog)
        {
            effects = gameObject.AddComponent<AudioSource>();
            effects.playOnAwake = false;
            effects.ignoreListenerPause = true;
            background = gameObject.AddComponent<AudioSource>();
            background.playOnAwake = false;
            background.loop = true;
            click = catalog.clickSound ? catalog.clickSound : Tone("Metal click", .13f, 260, 145);
            hover = catalog.hoverSound ? catalog.hoverSound : Tone("Soft hover", .055f, 610, 520);
            fallbackAmbience = Wind();
        }
        public void SetVolumes(MenuSettings settings)
        {
            effects.volume = settings.master * settings.effects;
            background.volume = settings.master * settings.ambience;
        }
        public void SetBiome(BiomeDefinition biome)
        {
            background.clip = biome.ambience ? biome.ambience : fallbackAmbience;
            background.Play();
        }
        public void Click() { if (effects) effects.PlayOneShot(click, .65f); }
        public void Hover() { if (effects) effects.PlayOneShot(hover, .22f); }

        static AudioClip Tone(string name, float duration, float start, float end)
        {
            const int rate = 22050;
            var data = new float[Mathf.CeilToInt(duration * rate)];
            float phase = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / data.Length;
                phase += Mathf.Lerp(start, end, t) * 2 * Mathf.PI / rate;
                data[i] = (Mathf.Sin(phase) + .25f * Mathf.Sin(phase * 2.71f)) *
                    Mathf.Sin(Mathf.PI * .5f * Mathf.Min(1, t * 30)) * Mathf.Exp(-t * 5) * .4f;
            }
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        static AudioClip Wind()
        {
            const int rate = 22050, seconds = 12;
            var data = new float[rate * seconds];
            var random = new System.Random(1401);
            float smooth = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate;
                smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2 - 1, .035f);
                float seam = Mathf.Sin(Mathf.PI * i / (data.Length - 1));
                data[i] = (smooth * .24f + Mathf.Sin(t * Mathf.PI * 2 * 55) * .012f) * seam * seam;
            }
            var clip = AudioClip.Create("Distant wind", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        void OnDestroy()
        {
            // External clips are assets; only generated clips are owned by this component.
            if (click && click.name == "Metal click") Destroy(click);
            if (hover && hover.name == "Soft hover") Destroy(hover);
            if (fallbackAmbience) Destroy(fallbackAmbience);
        }
    }
}
