using System.Collections.Generic;
using System.Globalization;
using Basis.BasisUI;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// The look of the picture, the effects that can be mixed into it, and how the camera behaves. One choice says which few of the effects are shown,
    /// and the same four sliders show them all.
    /// </summary>
    internal sealed class EffectsDrawer : CameraDrawerPage
    {
        public override string Name => "Effects";
        public override int Order => -30;
        public override FocusableButtonState GetState(BasisHandHeldCamera camera) => new FocusableButtonState { labelKey = CameraEffectTexts.TitleKey, spriteName = "Setting/Effects" };
        public override bool IsAvailable(BasisHandHeldCamera camera) => camera.MetaData.bloom != null;
        public override void Build(CameraDrawerContent content) => new EffectsControls(content.Camera).Build(content);
    }

    /// <summary>One camera's effects drawer.</summary>
    internal sealed class EffectsControls
    {
        private const int Sliders = 4;
        private static readonly BasisCameraEffectSlider MotionBlur = BasisCameraEffectSliders.Find(BasisCameraEffectSliders.MotionBlur);

        private enum Kind { Main, Lens, Colour, Print, Scene, Added }
        private struct Page
        {
            public Kind kind;
            public string name;
            /// <summary>Which of the added effects are on it.</summary>
            public int first;
        }
        /// <summary>What a slider stands for at the moment.</summary>
        private struct Shown
        {
            public bool isStrength;
            public BasisCameraEffectSlider own;
            public CameraEffect added;
            public bool Any => isStrength || own != null || added != null;
            public bool Is(in Shown other) => isStrength == other.isStrength && own == other.own && added == other.added;
        }

        private readonly BasisHandHeldCamera _camera;
        private readonly CameraEffectTexts.Looks _looks = new CameraEffectTexts.Looks();
        private readonly List<Page> _pages = new List<Page>();
        private readonly SliderField[] _fields = new SliderField[Sliders];
        private readonly Shown[] _shown = new Shown[Sliders];
        private bool _changing;
        private int _page;

        public EffectsControls(BasisHandHeldCamera camera) => _camera = camera;

        public void Build(CameraDrawerContent content)
        {
            AddPages();
            content.UseRows();
            content.AddChoice(CameraEffectTexts.LookKey, () => _looks.Count, _looks.NameOf, () => _looks.IndexOf(_camera), at => _camera.SetLook(_looks.IdOf(at)), standard: () => 0);
            string[] behaviours = CameraEffectTexts.Texts(CameraEffectTexts.BehaviourKeys);
            content.AddChoice(CameraEffectTexts.BehaviourKey, () => behaviours.Length, at => behaviours[at], () => (int)_camera.Body, at => _camera.SetBehaviour((BasisCameraBodyKind)at), standard: () => 0, missing: at => _camera.CaptureMode.IsBusy(_camera) ? behaviours[at] : null);
            content.AddChoice("camera.sliders", () => _pages.Count, at => _pages[at].name, () => _page, at => _page = at);

            string[] stamps = CameraEffectTexts.Texts(CameraEffectTexts.StampKeys), borders = CameraEffectTexts.Texts(CameraEffectTexts.BorderKeys);
            content.AddChoice(CameraEffectTexts.StampKey, () => stamps.Length, at => stamps[at], () => (int)_camera.PhotoStamp, at => _camera.SetPhotoStamp((BasisCameraStamp)at), () => Is(Kind.Print), () => (int)_camera.LookStamp);
            content.AddChoice(CameraEffectTexts.BorderKey, () => borders.Length, at => borders[at], () => (int)_camera.PhotoBorder, at => _camera.SetPhotoBorder((BasisCameraPrintBorder)at), () => Is(Kind.Print), () => (int)_camera.LookBorder);
            foreach (BasisCameraEffect effect in BasisCameraEffects.All)
            {
                AddSceneEffect(content, effect);
            }
            string[] offOn = CameraEffectTexts.Texts(BasisHandHeldCamera.OffOnKeys);
            content.AddChoice(BasisHandHeldCamera.MotionBlurKey, () => offOn.Length, at => offOn[at], () => _camera.HasMotionBlur ? 1 : 0, at => _camera.SetMotionBlur(at == 1), () => Is(Kind.Scene), () => _camera.EffectStandard(MotionBlur) > 0f ? 1 : 0);
            string[] fog = CameraEffectTexts.Texts(BasisHandHeldCamera.FogKeys);
            content.AddChoice(BasisHandHeldCamera.FogKey, () => fog.Length, at => fog[at], () => _camera.FogOff ? 1 : 0, at => _camera.SetFogOff(at == 1), () => Is(Kind.Scene), () => 0);
            AddAddedChoices(content);

            for (int Index = 0; Index < Sliders; Index++)
            {
                int at = Index;
                _fields[at] = content.AddSlider("camera.sliders", 0f, 1f, 1f, () => ValueOf(_shown[at]), value => Set(_shown[at], value), shown: () => Look(at));
            }
            content.AddReset(IsChanged, Reset);
        }

        private void AddPages()
        {
            AddPage(Kind.Main, "camera.sliders.main");
            AddPage(Kind.Lens, "camera.lens");
            AddPage(Kind.Colour, "camera.colour");
            AddPage(Kind.Print, "camera.sliders.print");
            AddPage(Kind.Scene, "camera.sliders.scene");
            string more = CameraText.Of("camera.sliders.more");
            for (int First = 0; First < CameraEffects.All.Count; First += Sliders)
            {
                int number = First / Sliders + 1;
                _pages.Add(new Page { kind = Kind.Added, name = number == 1 ? more : more + " " + number.ToString(CultureInfo.InvariantCulture), first = First });
            }
        }
        private void AddPage(Kind kind, string key) => _pages.Add(new Page { kind = kind, name = CameraText.Of(key) });
        private bool Is(Kind kind) => _pages[_page].kind == kind;

        private void AddSceneEffect(CameraDrawerContent content, BasisCameraEffect effect)
        {
            bool can = BasisHandHeldCamera.CanDrawEffect(effect);
            string unavailable = CameraText.Of(BasisCameraEffects.UnavailableKey);
            content.AddChoice(BasisCameraEffects.NameKey(effect), () => can ? BasisCameraEffects.UseKeys.Length : 1, at => can ? _camera.EffectTexts.Choice(effect, (BasisCameraEffectUse)at) : unavailable, () => can ? (int)_camera.EffectUse(effect) : 0,
                at => _camera.SetEffectUse(effect, BasisCameraEffects.Sanitize(at)), () => Is(Kind.Scene), () => 0, at => can ? null : unavailable);
        }
        private void AddAddedChoices(CameraDrawerContent content)
        {
            for (int Index = 0; Index < CameraEffects.All.Count; Index++)
            {
                CameraEffect effect = CameraEffects.All[Index];
                if (effect.Options == null)
                {
                    continue;
                }
                int first = Index - Index % Sliders;
                string[] names = CameraEffectTexts.Texts(effect.Options);
                content.AddChoice(effect.Label, () => names.Length, at => names[at], () => (int)_camera.EffectValue(effect), at => _camera.SetEffect(effect, at), () => Is(Kind.Added) && _pages[_page].first == first, () => (int)_camera.EffectStandard(effect));
            }
        }

        /// <summary>Asked for every slider before its value is: gives it the effect it stands for now.</summary>
        private bool Look(int at)
        {
            Shown now = At(at);
            SliderField field = _fields[at];
            if (field == null)
            {
                return false;
            }
            if (now.Any && !now.Is(_shown[at]))
            {
                Give(field, now);
            }
            _shown[at] = now;
            return now.Any;
        }
        private Shown At(int at)
        {
            Page page = _pages[_page];
            if (page.kind == Kind.Scene && !_camera.HasMotionBlur)
            {
                return default;
            }
            if (page.kind == Kind.Added)
            {
                int index = page.first + at;
                CameraEffect effect = index < CameraEffects.All.Count ? CameraEffects.All[index] : null;
                return new Shown { added = effect != null && effect.Options == null ? effect : null };
            }
            if (page.kind == Kind.Main && _camera.HasLook && at-- == 0)
            {
                return new Shown { isStrength = true };
            }
            for (int Index = 0; Index < BasisCameraEffectSliders.All.Count; Index++)
            {
                BasisCameraEffectSlider slider = BasisCameraEffectSliders.All[Index];
                if (slider.Where == GroupOf(page.kind) && at-- == 0)
                {
                    return new Shown { own = slider };
                }
            }
            return default;
        }
        private static BasisCameraEffectSlider.Group? GroupOf(Kind kind) => kind switch
        {
            Kind.Main => BasisCameraEffectSlider.Group.Main,
            Kind.Lens => BasisCameraEffectSlider.Group.Lens,
            Kind.Colour => BasisCameraEffectSlider.Group.Colour,
            Kind.Scene => BasisCameraEffectSlider.Group.Scene,
            _ => null,
        };
        private void Give(SliderField field, Shown shown)
        {
            // Moving the ends of a slider moves its value, which is nobody's choice.
            _changing = true;
            if (shown.isStrength)
            {
                Give(field, CameraEffectTexts.StrengthKey, 0f, 100f, 5f, () => 100f);
            }
            else if (shown.own == MotionBlur)
            {
                // The switch above it is what turns it off; at 0 the slider would vanish while it is held.
                Give(field, shown.own.LabelKey, 1f, shown.own.Max, shown.own.Step, () => Rounded(_camera.MotionBlurStandard));
            }
            else if (shown.own != null)
            {
                Give(field, shown.own.LabelKey, shown.own.Min, shown.own.Max, shown.own.Step, () => Rounded(_camera.EffectStandard(shown.own)));
            }
            else
            {
                Give(field, shown.added.Label, shown.added.Min, shown.added.Max, shown.added.Step, () => Rounded(_camera.EffectStandard(shown.added)));
            }
            field.slider.SetValueWithoutNotify(ValueOf(shown));
            _changing = false;
        }
        private static void Give(SliderField field, string label, float min, float max, float step, System.Func<float?> standard)
        {
            field.Configure(CameraText.Of(label), min, max, step, false);
            field.SetDefault(label, standard);
        }
        private float ValueOf(Shown shown)
        {
            return Rounded(shown.isStrength ? _camera.LookStrength * 100f : shown.own != null ? _camera.EffectValue(shown.own) : shown.added != null ? _camera.EffectValue(shown.added) : 0f);
        }
        /// <summary>As the box writes it, so that 35.0001 is not another value than 35.</summary>
        private static float Rounded(float value) => UnityEngine.Mathf.Round(value * 100f) / 100f;
        /// <summary>To a whole number on a slider that goes in whole steps. A part of a look may lie between two, and is met exactly.</summary>
        private static float Settle(float value, float step, float standard)
        {
            if (UnityEngine.Mathf.Abs(value - standard) < 0.01f)
            {
                return standard;
            }
            return step >= 1f && step == (int)step ? UnityEngine.Mathf.Round(value) : value;
        }
        private void Set(Shown shown, float value)
        {
            if (_changing)
            {
                return;
            }
            if (shown.isStrength)
            {
                _camera.SetLookStrength(UnityEngine.Mathf.Round(value) / 100f);
            }
            else if (shown.own != null)
            {
                _camera.SetEffect(shown.own, Settle(value, shown.own.Step, _camera.EffectStandard(shown.own)));
            }
            else if (shown.added != null)
            {
                _camera.SetEffect(shown.added, Settle(value, shown.added.Step, _camera.EffectStandard(shown.added)));
            }
        }

        private bool IsChanged()
        {
            if (_camera.HasLook || _camera.FogOff || _camera.Body != BasisCameraBodyKind.Digital || _camera.IsLookChanged())
            {
                return true;
            }
            foreach (BasisCameraEffect effect in BasisCameraEffects.All)
            {
                if (_camera.EffectUse(effect) != BasisCameraEffectUse.LikeSettings)
                {
                    return true;
                }
            }
            return false;
        }
        private void Reset()
        {
            foreach (BasisCameraEffect effect in BasisCameraEffects.All)
            {
                _camera.SetEffectUse(effect, BasisCameraEffectUse.LikeSettings);
            }
            _camera.SetFogOff(false);
            _camera.SetBehaviour(BasisCameraBodyKind.Digital);
            _camera.SetLook(CameraLooks.None);
        }
    }
}
