using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Zachet.Menu
{
    // References to authored scene objects. Runtime code only changes their state and values.
    public sealed class MainMenuView : MonoBehaviour
    {
        [Header("Scene services")]
        public Camera mainCamera;
        public MenuAudio audioFeedback;
        public MenuLandscape landscape;
        [Header("Pages")]
        public CanvasGroup content;
        public GameObject home;
        public GameObject heroes;
        public GameObject settings;
        public Button homeFocus;
        public Button heroesFocus;
        public Button settingsFocus;
        [Header("Landscape")]
        public TMP_Text biomeLabel;
        [Header("Heroes")]
        public HeroSlot[] heroSlots;
        public TMP_Text heroDescription;
        public TMP_Text heroStatus;
        public Button startButton;
        [Header("Sound settings")]
        public Slider masterSlider;
        public Slider effectsSlider;
        public Slider ambienceSlider;
        public TMP_Text masterValue;
        public TMP_Text effectsValue;
        public TMP_Text ambienceValue;
        [Header("Display settings")]
        public TMP_Text resolutionValue;
        public TMP_Text displayModeValue;
        public TMP_Text qualityValue;
        [Header("Advanced graphics")]
        public GameObject graphics;
        public Slider renderScaleSlider;
        public TMP_Text renderScaleValue;
        public TMP_Text shadowsValue, shadowDistanceValue, texturesValue, filteringValue, antialiasingValue, lodValue, vsyncValue;
        [Header("Persistent dialog")]
        public GameObject modal;
        public TMP_Text dialogTitle;
        public TMP_Text dialogMessage;
        public TMP_Text acceptCaption;
        public TMP_Text cancelCaption;
        public Button dialogCancel;

        [Serializable]
        public sealed class HeroSlot
        {
            public Button button;
            public Image frame;
            public Image portrait;
            public Sprite fallbackPortrait;
            public TMP_Text title;
            public TMP_Text role;
            public TMP_Text stats;
        }
    }
}
