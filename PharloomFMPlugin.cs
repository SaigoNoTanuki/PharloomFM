using BepInEx;
using HarmonyLib;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static System.Net.Mime.MediaTypeNames;

namespace PharloomFM
{
    [BepInAutoPlugin("io.github.saigonotanuki.pharloomfm","PharloomFM","1.0.0")]
    public partial class PharloomFMPlugin : BaseUnityPlugin
    {
        private readonly Assembly assembly = Assembly.GetExecutingAssembly();
        private static Dictionary<string, AudioClip> Tracks = new Dictionary<string, AudioClip>();
        private List<string> trackNames = new List<string>();
        internal AssetBundle pBundle;
        private Font iconFont;
        private AudioSource radioSource;
        GameObject canvasObject;
        Canvas canvas;
        private int currentTrackIndex = -1;
        private bool shuffleEnabled = false;
        private List<int> playHistory = new List<int>();
        private int historyPosition = -1;
        private float hotkeyCooldown = 0f;
        internal static bool RadioModeActive { get; private set; }

        private void Awake()
        {
            var harmony = new Harmony("io.github.saigonotanuki.pharloomfm");
            harmony.PatchAll();

            radioSource = gameObject.AddComponent<AudioSource>();
            radioSource.playOnAwake = false;
            radioSource.loop = false;
            radioSource.spatialBlend = 0f;

            using (Stream s = assembly.GetManifestResourceStream("PharloomFM.Assets.pharloomfm"))
            {
                if (s != null)
                {
                    pBundle = AssetBundle.LoadFromStream(s);
                    if (pBundle != null)
                    {
                        Logger.LogInfo("Bundle built correctly");
                        AudioClip[] clipList = pBundle.LoadAllAssets<AudioClip>();
                        foreach (AudioClip clip in clipList)
                        {
                            string trackName = clip.name.Replace("Silksong OST - ", "").Replace(".wav", "");
                            Tracks.Add(trackName, clip);
                            trackNames.Add(trackName);
                        }
                        iconFont = pBundle.LoadAsset<Font>("Font Awesome 7 Free-Solid-900");
                        Logger.LogInfo("Clips stored.");
                    }
                    else Logger.LogInfo("Bundle is null");
                }
                else Logger.LogInfo("Couldn't find stream");
            }
            CreateUI();
            Logger.LogInfo("PharloomFM has loaded!");
        }

        private void Update()
        {
            if (hotkeyCooldown > 0f) hotkeyCooldown -= Time.unscaledDeltaTime;

            if (hotkeyCooldown <= 0f && Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.R))
            {
                ToggleUI();
                hotkeyCooldown = 0.3f;
            }

            if (radioSource.clip != null && !radioSource.isPlaying && radioSource.time >= radioSource.clip.length)
            {
                NextTrack();
            }
        }

        private void CreateUI()
        {
            GameObject eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();

            canvasObject = new GameObject("pUI");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();
            canvasObject.AddComponent<GraphicRaycaster>();

            GameObject panel = new GameObject("MainPanel");
            panel.transform.SetParent(canvasObject.transform, false);
            panel.AddComponent<CanvasRenderer>();
            panel.AddComponent<UnityEngine.UI.Image>();

            UnityEngine.UI.Image panelImage = panel.GetComponent<UnityEngine.UI.Image>();
            panelImage.color = new Color(0.08f, 0.08f, 0.12f, 0.95f);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(800, 900);
            panelRect.anchoredPosition = Vector2.zero;

            ScrollRect scrollRect = panel.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(panel.transform, false);

            RectTransform viewportRect = viewport.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;

            viewport.AddComponent<RectMask2D>();

            GameObject content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);

            RectTransform contentRect = content.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0, 1);
            contentRect.anchorMax = new Vector2(1, 1);
            contentRect.pivot = new Vector2(0.5f, 1);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;

            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 5;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewportRect;
            scrollRect.content = contentRect;
            scrollRect.scrollSensitivity = 50f;

            viewportRect.offsetMin = new Vector2(0, 80);

            GameObject controls = new GameObject("Controls");
            controls.transform.SetParent(panel.transform, false);

            RectTransform controlsRect = controls.AddComponent<RectTransform>();
            controlsRect.anchorMin = new Vector2(0, 0);
            controlsRect.anchorMax = new Vector2(1, 0);
            controlsRect.pivot = new Vector2(0.5f, 0);
            controlsRect.anchoredPosition = Vector2.zero;
            controlsRect.sizeDelta = new Vector2(0, 80);

            HorizontalLayoutGroup controlLayout =
                controls.AddComponent<HorizontalLayoutGroup>();

            controlLayout.spacing = 10;
            controlLayout.padding = new RectOffset(10, 10, 10, 10);
            controlLayout.childControlWidth = true;
            controlLayout.childControlHeight = true;
            controlLayout.childForceExpandWidth = true;
            controlLayout.childForceExpandHeight = true;

            CreateControlButton(controls.transform, "\uf04a", PreviousTrack);
            CreateControlButton(controls.transform, "\uf04b", TogglePlayback);
            CreateControlButton(controls.transform, "\uf04e", NextTrack);
            CreateControlButton(controls.transform, "\uf074", ToggleShuffle);
            CreateVolumeSlider(controls.transform);

            foreach (string song in Tracks.Keys)
            {
                GameObject songButton = new GameObject();
                songButton.transform.SetParent(content.transform, false);
                UnityEngine.UI.Image image = songButton.AddComponent<UnityEngine.UI.Image>();
                Button btn = songButton.AddComponent<Button>();
                btn.targetGraphic = image;
                image.color = new Color(0.18f, 0.18f, 0.25f, 1f);

                RectTransform btnRect = songButton.GetComponent<RectTransform>();

                btn.transition = Selectable.Transition.ColorTint;
                btn.colors = new ColorBlock
                {
                    normalColor = new Color(0.18f, 0.18f, 0.25f),
                    highlightedColor = new Color(0.3f, 0.3f, 0.4f),
                    pressedColor = new Color(0.1f, 0.1f, 0.18f),
                    selectedColor = new Color(0.3f, 0.3f, 0.4f),
                    disabledColor = Color.gray,
                    colorMultiplier = 1f,
                    fadeDuration = 0.1f
                };

                GameObject textObject = new GameObject("SongName");
                textObject.transform.SetParent(songButton.transform, false);

                UnityEngine.UI.Text text =
                textObject.AddComponent<UnityEngine.UI.Text>();

                text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                text.text = song;
                text.fontSize = 20;
                text.alignment = TextAnchor.MiddleCenter;
                text.color = Color.white;

                RectTransform textRect = textObject.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;

                LayoutElement element = songButton.AddComponent<LayoutElement>();
                element.minHeight = 50;
                element.preferredHeight = 50;

                btn.onClick.AddListener(() =>
                {
                    PlayTrack(trackNames.IndexOf(song));
                });
            }
            DontDestroyOnLoad(eventSystem);
            DontDestroyOnLoad(canvasObject);
            canvas.enabled = false;
        }

        private void CreateControlButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            GameObject buttonObject = new GameObject(label);
            buttonObject.transform.SetParent(parent, false);

            UnityEngine.UI.Image image = buttonObject.AddComponent<UnityEngine.UI.Image>();
            image.color = new Color(0.18f, 0.18f, 0.25f);

            Button button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);

            GameObject textObject = new GameObject("Text");
            textObject.transform.SetParent(buttonObject.transform, false);

            UnityEngine.UI.Text text = textObject.AddComponent<UnityEngine.UI.Text>();
            text.font = iconFont;
            text.text = label;
            text.fontSize = 18;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;

            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
        }

        private void ToggleUI()
        {
            canvas.enabled = !canvas.enabled;
        }

        private void PlayTrack(int index, bool addToHistory = true)
        {
            if (index < 0 || index >= trackNames.Count) return;

            RadioModeActive = true;

            AudioManager audioManager = FindFirstObjectByType<AudioManager>();

            if (audioManager != null) audioManager.StopAndClearMusic();

            currentTrackIndex = index;

            if (addToHistory)
            {
                if (historyPosition < playHistory.Count - 1)
                {
                    playHistory.RemoveRange(historyPosition + 1, playHistory.Count - historyPosition - 1);
                }
                playHistory.Add(index);
                historyPosition = playHistory.Count - 1;
            }

            string song = trackNames[index];

            if (Tracks.TryGetValue(song, out AudioClip clip))
            {
                radioSource.clip = clip;
                radioSource.Play();
            }
        }

        private void PreviousTrack()
        {
            if (historyPosition <= 0) return;

            historyPosition--;

            int previous = playHistory[historyPosition];

            PlayTrack(previous, false);
        }

        private void NextTrack()
        {
            if (trackNames.Count == 0) return;

            if (historyPosition < playHistory.Count - 1)
            {
                historyPosition++;

                PlayTrack(playHistory[historyPosition], false);
                return;
            }

            int next;

            if (shuffleEnabled && trackNames.Count > 1)
            {
                do
                {
                    next = UnityEngine.Random.Range(0, trackNames.Count);
                }
                while (next == currentTrackIndex);
            }
            else
            {
                next = (currentTrackIndex + 1) % trackNames.Count;
            }

            PlayTrack(next);
        }

        private void TogglePlayback()
        {
            if (radioSource.isPlaying)
            {
                radioSource.Pause();
                RadioModeActive = false;
            }
            else if (radioSource.clip != null && radioSource.time < radioSource.clip.length)
            {
                radioSource.UnPause();
            }
            else if (trackNames.Count > 0)
            {
                PlayTrack(currentTrackIndex < 0 ? 0 : currentTrackIndex);
            }
        }

        private void ToggleShuffle()
        {
            shuffleEnabled = !shuffleEnabled;

            Logger.LogInfo($"Shuffle: {shuffleEnabled}");
        }

        private void CreateVolumeSlider(Transform parent)
        {
            GameObject sliderObject = new GameObject("VolumeSlider");
            sliderObject.transform.SetParent(parent, false);

            UnityEngine.UI.Image background = sliderObject.AddComponent<UnityEngine.UI.Image>();
            background.color = new Color(0.12f, 0.12f, 0.18f);

            Slider slider = sliderObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = radioSource.volume;
            slider.direction = Slider.Direction.LeftToRight;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderObject.transform, false);

            RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0, 0.25f);
            fillAreaRect.anchorMax = new Vector2(1, 0.75f);
            fillAreaRect.offsetMin = new Vector2(10, 0);
            fillAreaRect.offsetMax = new Vector2(-10, 0);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);

            UnityEngine.UI.Image fillImage = fill.AddComponent<UnityEngine.UI.Image>();
            fillImage.color = new Color(0.35f, 0.65f, 0.9f);

            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderObject.transform, false);

            RectTransform handleAreaRect = handleArea.AddComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(10, 0);
            handleAreaRect.offsetMax = new Vector2(-10, 0);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);

            UnityEngine.UI.Image handleImage = handle.AddComponent<UnityEngine.UI.Image>();
            handleImage.color = Color.white;

            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(18, 30);

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;

            slider.onValueChanged.AddListener(value =>
            {
                radioSource.volume = value;
            });

            LayoutElement element = sliderObject.AddComponent<LayoutElement>();
            element.preferredWidth = 150;
            element.minWidth = 100;
        }
    }

    [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.ApplyMusicCue))]
    public static class MusicCuePatch
    {
        private static bool Prefix()
        {
            return !PharloomFMPlugin.RadioModeActive;
        }
    }
}
