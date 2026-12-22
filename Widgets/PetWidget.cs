using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vesper.Models;
using Vesper.Services;

namespace Vesper.Widgets
{
    public sealed class PetWidget : VesperWidgetBase
    {
        private enum PetActivity
        {
            Idle,
            Walking,
            Sleeping,
            Eating,
            Drinking,
            Playing,
            Sunbathing,
            Grooming,
            Stretching,
            Sniffing,
            Curious,
            MusicVibing,
            Kneading,
            WalkingToGate
        }

        private sealed class Particle
        {
            public double X, Y, Vx, Vy, Life, MaxLife, Size;
            public string Kind;
        }

        private sealed class WeatherDrop
        {
            public double X, Y, Speed, Len;
        }

        private sealed class GlassBead
        {
            public double X, Y, Speed, Size;
        }

        private sealed class DustMote
        {
            public double X, Y, Phase, Radius, Speed;
        }

        private readonly AudioVisualizerService _audio;
        private readonly Action _saveSettingsCallback;
        private readonly Grid _root = new Grid();
        private readonly PetSceneCanvas _scene;
        private readonly Border _hudTop;
        private readonly TextBlock _petNameLabel;
        private readonly StackPanel _miniBarsPanel;
        private readonly Border _careDock;
        private readonly StackPanel _careButtonsPanel;

        private readonly PetRigState _rig = new PetRigState();

        // Simulation state (normalized room coords)
        private PetActivity _activity = PetActivity.Idle;
        private PetSpecies _lastSpecies = (PetSpecies)(-1);
        private double _petX = 0.43;
        private double _targetX = 0.43;
        private double _petAnchorYNorm = 0.78;
        private int _catPerchTier = -1; // -1 floor, 0 cubby, 1 mid shelf, 2 top perch
        private int _targetCatTier = -1;
        private bool _birdOnSwing;
        // Bird room-wide random flying & gliding state
        private bool _birdRoomFlying;
        private double _birdFlyTargetX = 0.5;
        private double _birdFlyTargetY = 0.35;
        private double _birdFlyY = 0.42;
        private double _birdFlyVx;
        private double _birdFlyVy;
        private double _birdGlideCycle;
        private double _toySquash;
        private bool _facingRight = true;
        private double _animTime;
        private double _activityTimer = 3.2;
        private double _blinkTimer = 3.0;
        private bool _isBlinking;
        private double _earTwitchTimer = 4.0;
        private double _earTwitchPulse;
        private double _happyWiggle;
        private double _curtainAnim = 1.0;
        private double _gateAnim;
        private double _cordPullBounce;
        private double _pomSwingVel;
        private double _pomSwingPos;
        private double _birdSwingPos;
        private double _birdSwingVel;
        private double _landingSquash;
        private double _cushionIndent;
        private double _zoomieBurst;
        private double _eatSipTick;
        private double _popcornY;
        private double _popcornVy;
        private double _lastCursorNormX = 0.5;
        private double _lastCursorNormY = 0.5;
        private double _exitFade = 1.0;
        private double _prevPetXNorm = 0.43;

        // Gravity / drag offset (DIPs)
        private double _petYOffset;
        private double _petVy;
        private bool _petInAir;

        // Drag & drop
        private bool _pointerDownOnPet;
        private bool _isDraggingPet;
        private bool _forwardedExternalDrag;
        private bool _isDraggingToy;
        private bool _isDraggingCord;
        private Point _pointerDownPos;
        private Point _lastDragPos;
        private double _dragVelX;
        private double _dragVelY;

        // Persistent resting toy in room
        private bool _toyVisible = true;
        private double _toyX = 0.49;
        private double _toyY = 0.78;
        private double _toyVx;
        private double _toyVy;
        private double _toySpin;
        private bool _toyBouncing;
        private int _toyBounceCount;
        private DateTime _lastTickUtc = DateTime.UtcNow;

        // Audio reactivity
        private bool _musicIsPlaying;
        private float _audioLevel;
        private float _smoothBass;
        private float _prevBass;
        private double _musicEnergy;
        private double _beatPulse;

        private WeatherData _weather = new WeatherData();
        private double _lastSaveTick;
        private double _lastDecayTick;
        private bool _isHovered;

        // Interactive hit rectangles (DIPs)
        private Rect _hitWindow;
        private Rect _hitCord;
        private Rect _hitGate;
        private Rect _hitLamp;
        private Rect _hitPlant;
        private Rect _hitCan;
        private Rect _hitSpeaker;
        private Rect _hitPet;
        private Rect _hitToy;
        private Rect _hitPom;
        private Rect _hitFoodBowl;
        private Rect _hitWaterBowl;

        private readonly List<Particle> _particles = new List<Particle>();
        private readonly List<WeatherDrop> _drops = new List<WeatherDrop>();
        private readonly List<GlassBead> _beads = new List<GlassBead>();
        private readonly List<DustMote> _motes = new List<DustMote>();
        private readonly Random _rng = new Random();

        public bool IsPetOutside { get; private set; }
        public double GateNormY { get { return 0.71; } }

        public event Action<PetSpecies, double> PetRequestedExit;
        public event Action<Point> PetDragHandoffStart;
        public event Action<Point> PetDragHandoffMove;
        public event Action<Point> PetDragHandoffEnd;
        public event Action CallHomeRequested;
        public event Action GateToggled;

        public override WidgetKind Kind { get { return WidgetKind.Pet; } }
        public override string DisplayTitle { get { return "Pet Room"; } }

        public PetWidget(AudioVisualizerService audio, Action saveSettingsCallback)
        {
            _audio = audio;
            _saveSettingsCallback = saveSettingsCallback;

            for (int i = 0; i < 30; i++)
            {
                _drops.Add(new WeatherDrop
                {
                    X = _rng.NextDouble(),
                    Y = _rng.NextDouble(),
                    Speed = 0.45 + _rng.NextDouble() * 0.45,
                    Len = 0.03 + _rng.NextDouble() * 0.035
                });
            }
            for (int i = 0; i < 14; i++)
            {
                _beads.Add(new GlassBead
                {
                    X = _rng.NextDouble(),
                    Y = _rng.NextDouble(),
                    Speed = 0.015 + _rng.NextDouble() * 0.035,
                    Size = 1.2 + _rng.NextDouble() * 1.4
                });
            }
            for (int i = 0; i < 20; i++)
            {
                _motes.Add(new DustMote
                {
                    X = _rng.NextDouble(),
                    Y = _rng.NextDouble(),
                    Phase = _rng.NextDouble() * Math.PI * 2.0,
                    Radius = 0.9 + _rng.NextDouble() * 1.5,
                    Speed = 0.012 + _rng.NextDouble() * 0.018
                });
            }

            _scene = new PetSceneCanvas(this);
            _scene.ClipToBounds = true;
            _root.ClipToBounds = true;
            _scene.MouseLeftButtonDown += OnSceneMouseDown;
            _scene.MouseMove += OnSceneMouseMove;
            _scene.MouseLeftButtonUp += OnSceneMouseUp;
            _scene.LostMouseCapture += OnSceneLostCapture;
            _root.Children.Add(_scene);

            // Top-left minimal pet badge & micro stat bars
            _hudTop = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(14, 12, 0, 0),
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(13, 8, 13, 10),
                BorderThickness = new Thickness(1),
                UseLayoutRounding = true,
                IsHitTestVisible = false
            };
            StackPanel topStack = new StackPanel();
            _petNameLabel = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 10.5,
                Padding = new Thickness(0, 0, 2, 0)
            };
            TextOptions.SetTextFormattingMode(_petNameLabel, TextFormattingMode.Display);
            _miniBarsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 1)
            };
            topStack.Children.Add(_petNameLabel);
            topStack.Children.Add(_miniBarsPanel);
            _hudTop.Child = topStack;
            _root.Children.Add(_hudTop);

            // Bottom floating care dock
            _careDock = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 12),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(7, 4, 7, 4),
                BorderThickness = new Thickness(1),
                UseLayoutRounding = true,
                Opacity = 0.0,
                Tag = "interactive"
            };
            _careButtonsPanel = new StackPanel { Orientation = Orientation.Horizontal };
            _careDock.Child = _careButtonsPanel;
            _root.Children.Add(_careDock);

            MouseEnter += delegate { _isHovered = true; UpdateDockVisibility(); };
            MouseLeave += delegate { _isHovered = false; UpdateDockVisibility(); };

            Content = _root;
        }

        private PetState State
        {
            get
            {
                if (Settings.Pet == null) Settings.Pet = new PetState();
                if (!Settings.Pet.BowlLevelsInitialized)
                {
                    Settings.Pet.FoodBowlLevel = 82;
                    Settings.Pet.WaterBowlLevel = 84;
                    Settings.Pet.BowlLevelsInitialized = true;
                }
                return Settings.Pet;
            }
        }

        public void SetPetOutside(bool outside)
        {
            IsPetOutside = outside;
            if (!outside)
            {
                _petX = 0.87;
                _targetX = 0.56;
                _exitFade = 1.0;
                _facingRight = false;
                _birdOnSwing = false;
                _petYOffset = 0;
                _petInAir = false;
                _activity = PetActivity.Walking;
                _activityTimer = 3.2;
                _rig.TailInitialized = false;
            }
            RebuildCareDock();
            RefreshTopHud();
            _scene.InvalidateVisual();
        }

        public void TriggerReturnEnterAt(double normX)
        {
            IsPetOutside = false;
            _petX = Math.Max(0.08, Math.Min(0.92, normX));
            _targetX = _petX;
            _prevPetXNorm = _petX;
            _exitFade = 1.0;
            _catPerchTier = -1;
            _targetCatTier = -1;
            _birdOnSwing = false;
            _petYOffset = 0;
            _petInAir = false;
            _activity = PetActivity.Idle;
            _activityTimer = 3.2;
            _rig.TailInitialized = false;
            RebuildCareDock();
            RefreshTopHud();
            _scene.InvalidateVisual();
        }

        public void TriggerReturnEnter()
        {
            IsPetOutside = false;
            _petX = 0.90;
            _targetX = 0.52;
            _exitFade = 1.0;
            _facingRight = false;
            _catPerchTier = -1;
            _targetCatTier = -1;
            _birdOnSwing = false;
            _petYOffset = 0;
            _petInAir = false;
            _activity = PetActivity.Walking;
            _activityTimer = 3.5;
            _rig.TailInitialized = false;
            RebuildCareDock();
            RefreshTopHud();
            _scene.InvalidateVisual();
        }

        protected override void ApplyThemeAndSettings()
        {
            ApplyOfflineDecay();
            PetSpecies sp = State.GetSpecies();
            if (_lastSpecies != sp)
            {
                _lastSpecies = sp;
                double homeX = (sp == PetSpecies.Bird) ? 0.165 : 0.43;
                _petX = homeX;
                _targetX = homeX;
                _prevPetXNorm = homeX;
                _catPerchTier = -1;
                _targetCatTier = -1;
                _birdOnSwing = false;
                _petYOffset = 0;
                _petVy = 0;
                _petInAir = false;
                _exitFade = 1.0;
                _activity = PetActivity.Idle;
                _activityTimer = 3.0 + _rng.NextDouble() * 2.0;
                _toyX = (sp == PetSpecies.Bird) ? 0.165 : 0.49;
                _toyY = 0.78;
                _toyBouncing = false;
                _toyVisible = (sp != PetSpecies.Bird);
                _rig.TailInitialized = false;
            }
            _curtainAnim = State.CurtainOpen ? 1.0 : 0.0;
            _gateAnim = State.GateOpen ? 1.0 : 0.0;
            RebuildCareDock();
            RefreshTopHud();
            UpdateDockVisibility();
            _scene.InvalidateVisual();
        }

        private void UpdateDockVisibility()
        {
            bool show = Settings.PetShowControlsAlways || _isHovered;
            _careDock.Opacity = show ? 0.96 : 0.0;
            _careDock.IsHitTestVisible = show;
        }

        private void RebuildCareDock()
        {
            _careButtonsPanel.Children.Clear();
            AddCareButton("Fill Food", TriggerFillFood);
            AddCareButton("Fill Water", TriggerFillWater);
            AddCareButton(State.GetSpecies() == PetSpecies.Bird ? "Swing" : "Toss Toy", TriggerTossToy);
            if (IsPetOutside)
                AddCareButton("Call Home", delegate { if (CallHomeRequested != null) CallHomeRequested(); });
            else
                AddCareButton(_activity == PetActivity.Sleeping ? "Wake" : "Sleep", TriggerToggleSleep);
            AddCareButton(State.CurtainOpen ? "Close Curtain" : "Sunlight", TriggerToggleCurtain);
            AddCareButton(State.GateOpen ? "Close Gate" : "Open Gate", TriggerToggleGate);
            AddCareButton(State.LampOn ? "Lamp Off" : "Lamp", TriggerToggleLamp);
        }

        private void AddCareButton(string label, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 5, 10, 5),
                Margin = new Thickness(1.5, 0, 1.5, 0),
                UseLayoutRounding = true,
                Cursor = Cursors.Hand,
                Tag = "interactive",
                Background = Brushes.Transparent
            };
            TextBlock tb = new TextBlock
            {
                Text = label,
                FontSize = 10,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.NoWrap,
                Padding = new Thickness(0, 0, 2, 0),
                Foreground = Theme.TextPrimaryBrush
            };
            TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Display);
            b.Child = tb;
            b.MouseEnter += delegate
            {
                b.Background = WithAlpha(Theme.Accent, 46);
                tb.Foreground = Theme.AccentBrush;
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
                tb.Foreground = Theme.TextPrimaryBrush;
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            _careButtonsPanel.Children.Add(b);
        }

        private void RefreshTopHud()
        {
            PetState st = State;
            _hudTop.Visibility = Settings.PetShowStatsMini ? Visibility.Visible : Visibility.Collapsed;
            _hudTop.Background = WithAlpha(Theme.Background, 152);
            _hudTop.BorderBrush = WithAlpha(Theme.Border, 180);

            _careDock.Background = WithAlpha(Theme.Background, 204);
            _careDock.BorderBrush = Theme.BorderBrush;

            string nm = string.IsNullOrWhiteSpace(st.Name) ? "Mochi" : st.Name.ToUpperInvariant();
            string statusTag = IsPetOutside ? "  ·  ROAMING" : ("  ·  DAY " + st.GetDaysTogether());
            _petNameLabel.Foreground = Theme.TextPrimaryBrush;
            _petNameLabel.Text = nm + "  ·  " + PetState.FormatSpeciesName(st.GetSpecies()).ToUpperInvariant() + statusTag;

            _miniBarsPanel.Children.Clear();
            AddMiniStat("FOOD", st.Hunger, false);
            AddMiniStat("H2O", st.Thirst, false);
            AddMiniStat("MOOD", st.Happiness, false);
            AddMiniStat("REST", st.Energy, false);
            AddMiniStat("SUN", st.Sunlight, true);
        }

        private void AddMiniStat(string label, double value, bool isLast)
        {
            double frac = Math.Max(0.05, Math.Min(1.0, value / 100.0));
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, isLast ? 0 : 9, 0), Width = 32 };
            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 7.5,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(0, 0, 1, 0),
                Foreground = Theme.TextMutedBrush
            };
            TextOptions.SetTextFormattingMode(lbl, TextFormattingMode.Display);
            sp.Children.Add(lbl);
            Grid g = new Grid { Height = 3.5, Margin = new Thickness(0, 2.5, 0, 0) };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(1.75), Background = WithAlpha(Theme.TextPrimary, 28) });
            g.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(1.75),
                Background = value < 35 ? WithAlpha(Theme.TextPrimary, 175) : Theme.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = new ScaleTransform(frac, 1.0)
            });
            sp.Children.Add(g);
            _miniBarsPanel.Children.Add(sp);
        }

        private void ApplyOfflineDecay()
        {
            PetState st = State;
            DateTime lastUtc;
            if (!DateTime.TryParse(st.LastUpdatedUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out lastUtc))
            {
                st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
                return;
            }
            double hours = (DateTime.UtcNow - lastUtc.ToUniversalTime()).TotalHours;
            if (hours <= 0.01) return;
            hours = Math.Min(72.0, hours);

            if (Settings.PetAutoCare)
            {
                st.Hunger = Math.Max(st.Hunger, 84);
                st.Thirst = Math.Max(st.Thirst, 84);
                st.Happiness = Math.Max(st.Happiness, 86);
                st.Energy = Math.Max(st.Energy, 82);
                st.Sunlight = Math.Max(st.Sunlight, 78);
                st.FoodBowlLevel = Math.Max(st.FoodBowlLevel, 65);
                st.WaterBowlLevel = Math.Max(st.WaterBowlLevel, 65);
            }
            else
            {
                st.Hunger = Math.Max(18, st.Hunger - hours * 1.8);
                st.Thirst = Math.Max(18, st.Thirst - hours * 2.2);
                st.Happiness = Math.Max(20, st.Happiness - hours * 1.4);
                st.Energy = Math.Min(100, Math.Max(22, st.Energy - hours * 0.6));
                st.Sunlight = Math.Max(20, st.Sunlight - hours * 0.9);
            }
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
        }

        public override void OnMediaUpdated(MediaSnapshot snap)
        {
            _musicIsPlaying = (snap != null && snap.HasSession && snap.IsPlaying);
        }

        public override void OnWeatherUpdated(WeatherData data)
        {
            if (data != null) _weather = data;
        }

        private bool IsDaytime()
        {
            if (Settings.PetSyncWeather && _weather != null && _weather.HasData)
                return _weather.IsDay;
            int h = DateTime.Now.Hour;
            return h >= 6 && h < 19;
        }

        private bool IsGoldenHour()
        {
            int h = DateTime.Now.Hour;
            return (h >= 6 && h <= 7) || (h >= 17 && h <= 18);
        }

        private bool IsRaining()
        {
            if (!Settings.PetSyncWeather || _weather == null || !_weather.HasData) return false;
            int c = _weather.WeatherCode;
            return (c >= 51 && c <= 67) || (c >= 80 && c <= 82) || c >= 95;
        }

        private bool IsSnowing()
        {
            if (!Settings.PetSyncWeather || _weather == null || !_weather.HasData) return false;
            int c = _weather.WeatherCode;
            return (c >= 71 && c <= 77) || c == 85 || c == 86;
        }

        private bool IsFoggy()
        {
            if (!Settings.PetSyncWeather || _weather == null || !_weather.HasData) return false;
            return _weather.WeatherCode == 45 || _weather.WeatherCode == 48;
        }

        private bool IsMusicActive()
        {
            if (!Settings.PetReactToMusic) return false;
            return _musicIsPlaying || _audioLevel > 0.08f;
        }

        // ---- Care Actions (NEVER force pet!) ----
        private void TriggerFillFood()
        {
            PetState st = State;
            st.FoodBowlLevel = 100;
            st.TotalFeeds++;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            SpawnBurst("crumb", 0.60, 0.72, 7);
            SaveAndRefreshHud();
        }

        private void TriggerFillWater()
        {
            PetState st = State;
            st.WaterBowlLevel = 100;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            SpawnBurst("drop", 0.67, 0.70, 5);
            SpawnBurst("ripple", 0.67, 0.74, 2);
            SaveAndRefreshHud();
        }

        private void TriggerWaterPlant()
        {
            PetState st = State;
            st.PlantGrowth = Math.Min(100, st.PlantGrowth + 8);
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            double px = (_hitWindow.Width > 10 && _scene.ActualWidth > 10) ? (_hitWindow.X + 26) / _scene.ActualWidth : 0.30;
            double py = (_hitWindow.Height > 10 && _scene.ActualHeight > 10) ? (_hitWindow.Bottom - 16) / _scene.ActualHeight : 0.48;
            SpawnBurst("mist", px, py, 6);
            SaveAndRefreshHud();
        }

        private void TriggerTossToy()
        {
            PetState st = State;
            PetSpecies sp = st.GetSpecies();
            st.TotalPlays++;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            if (sp == PetSpecies.Bird)
            {
                _birdSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 5.2;
                SpawnBurst("spark", 0.165, Math.Max(0.18, _petAnchorYNorm - 0.04), 4);
                SaveAndRefreshHud();
                return;
            }
            _toyVisible = true;
            _toyBouncing = true;
            _toyBounceCount = 0;
            _toyX = 0.32 + _rng.NextDouble() * 0.25;
            _toyY = 0.62;
            _toyVx = (_rng.NextDouble() < 0.5 ? -1 : 1) * (0.18 + _rng.NextDouble() * 0.14);
            _toyVy = -0.34;
            SpawnBurst("spark", _toyX, _toyY, 4);
            if (!IsPetOutside && _activity != PetActivity.Sleeping && st.Energy > 42 && _rng.NextDouble() < 0.38)
            {
                _activity = PetActivity.Curious;
                _activityTimer = 1.6;
                _facingRight = _toyX >= _petX;
            }
            SaveAndRefreshHud();
        }

        private void TriggerPetCuddle()
        {
            PetState st = State;
            st.Happiness = Math.Min(100, st.Happiness + 8);
            st.TotalPets++;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            _happyWiggle = 1.0;
            _earTwitchPulse = 1.0;
            SpawnBurst("heart", _petX, Math.Max(0.12, _petAnchorYNorm - 0.09), 3);
            if (st.GetSpecies() == PetSpecies.GuineaPig && _popcornY == 0)
                _popcornVy = -1.9;
            SaveAndRefreshHud();
        }

        private void TriggerToggleSleep()
        {
            if (_activity == PetActivity.Sleeping)
            {
                _activity = PetActivity.Stretching;
                _activityTimer = 2.6;
                _happyWiggle = 0.45;
            }
            else
            {
                _activity = PetActivity.Sleeping;
                _targetX = GetBedHomeX(State.GetSpecies());
                _targetCatTier = (State.GetSpecies() == PetSpecies.Cat) ? (_rng.NextDouble() < 0.65 ? 2 : 0) : -1;
                _activityTimer = 24.0;
            }
            RebuildCareDock();
            RefreshTopHud();
        }

        private void TriggerToggleCurtain()
        {
            State.CurtainOpen = !State.CurtainOpen;
            _cordPullBounce = 1.0;
            SaveAndRefreshHud();
            RebuildCareDock();
        }

        private void TriggerToggleGate()
        {
            State.GateOpen = !State.GateOpen;
            SaveAndRefreshHud();
            RebuildCareDock();
            if (GateToggled != null) GateToggled();
        }

        private void TriggerToggleLamp()
        {
            State.LampOn = !State.LampOn;
            SaveAndRefreshHud();
            RebuildCareDock();
        }

        private static double GetBedHomeX(PetSpecies sp)
        {
            if (sp == PetSpecies.Bird) return 0.165;
            if (sp == PetSpecies.Cat) return 0.16;
            if (sp == PetSpecies.Dog) return 0.165;
            return 0.17;
        }

        private static double GetFoodBowlX(PetSpecies sp)
        {
            return 0.60;
        }

        private static double GetWaterBowlX(PetSpecies sp)
        {
            return 0.67;
        }

        private static void GetBirdStandMetrics(double w, double h, double floorY, double s, out double cx, out double groundY, out double standBarY, out double swingY, out double barHalfW)
        {
            cx = w * 0.165;
            groundY = floorY + (h - floorY) * 0.25;
            barHalfW = 58 * s;
            standBarY = Math.Max(h * 0.44, groundY - 82 * s);
            swingY = Math.Max(h * 0.22, standBarY - 58 * s);
        }

        private static double GetBirdStandAnchorY(double w, double h, double floorY, double s)
        {
            double cx, gy, barY, swY, hw;
            GetBirdStandMetrics(w, h, floorY, s, out cx, out gy, out barY, out swY, out hw);
            return barY - 12.5 * (s * 1.24);
        }

        private void SaveAndRefreshHud()
        {
            RefreshTopHud();
            if (_saveSettingsCallback != null) _saveSettingsCallback();
        }

        private void SpawnBurst(string kind, double nx, double ny, int count)
        {
            for (int i = 0; i < count; i++)
            {
                double vx = (_rng.NextDouble() - 0.5) * 0.045;
                double vy = -0.045 - _rng.NextDouble() * 0.04;
                if (kind == "drop" || kind == "crumb") { vx = (_rng.NextDouble() - 0.5) * 0.025; vy = -0.015 + _rng.NextDouble() * 0.03; }
                else if (kind == "dust") { vx = (_rng.NextDouble() - 0.5) * 0.06; vy = -0.02 - _rng.NextDouble() * 0.02; }
                else if (kind == "mist") { vx = (_rng.NextDouble() - 0.5) * 0.03; vy = -0.055 - _rng.NextDouble() * 0.025; }
                _particles.Add(new Particle
                {
                    Kind = kind,
                    X = nx + (_rng.NextDouble() - 0.5) * 0.035,
                    Y = ny + (_rng.NextDouble() - 0.5) * 0.02,
                    Vx = vx,
                    Vy = vy,
                    Life = 0,
                    MaxLife = (kind == "dust" ? 0.55 : 1.1) + _rng.NextDouble() * 0.75,
                    Size = 0.8 + _rng.NextDouble() * 0.45
                });
            }
        }

        private void OnSceneMouseDown(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(_scene);
            _pointerDownPos = p;
            _lastDragPos = p;

            if (_toyVisible && _hitToy.Contains(p))
            {
                e.Handled = true;
                _isDraggingToy = true;
                _toyBouncing = false;
                _toyBounceCount = 0;
                _dragVelX = 0;
                _dragVelY = 0;
                _scene.CaptureMouse();
                return;
            }
            if (!IsPetOutside && _hitPet.Contains(p))
            {
                e.Handled = true;
                _pointerDownOnPet = true;
                _isDraggingPet = false;
                _dragVelX = 0;
                _dragVelY = 0;
                _scene.CaptureMouse();
                return;
            }
            if (_hitCord.Contains(p))
            {
                e.Handled = true;
                _isDraggingCord = true;
                _scene.CaptureMouse();
                return;
            }
            if (_hitGate.Contains(p))
            {
                e.Handled = true;
                TriggerToggleGate();
                return;
            }
            if (_hitWindow.Contains(p))
            {
                e.Handled = true;
                TriggerToggleCurtain();
                return;
            }
            if (_hitLamp.Contains(p))
            {
                e.Handled = true;
                TriggerToggleLamp();
                return;
            }
            if (_hitPlant.Contains(p) || _hitCan.Contains(p))
            {
                e.Handled = true;
                TriggerWaterPlant();
                return;
            }
            if (_hitPom.Contains(p))
            {
                e.Handled = true;
                _pomSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 6.5;
                return;
            }
            if (_hitSpeaker.Contains(p))
            {
                e.Handled = true;
                if (_scene.ActualWidth > 10 && _scene.ActualHeight > 10)
                    SpawnBurst("note", (_hitSpeaker.X + _hitSpeaker.Width * 0.5) / _scene.ActualWidth, _hitSpeaker.Y / _scene.ActualHeight, 2);
                return;
            }
            if (_hitFoodBowl.Contains(p))
            {
                e.Handled = true;
                TriggerFillFood();
                return;
            }
            if (_hitWaterBowl.Contains(p))
            {
                e.Handled = true;
                TriggerFillWater();
                return;
            }
        }

        private void OnSceneMouseMove(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(_scene);
            double w = Math.Max(100, _scene.ActualWidth);
            double h = Math.Max(100, _scene.ActualHeight);
            _lastCursorNormX = p.X / w;
            _lastCursorNormY = p.Y / h;

            if (_pointerDownOnPet)
            {
                double dist = Math.Abs(p.X - _pointerDownPos.X) + Math.Abs(p.Y - _pointerDownPos.Y);
                if (dist >= 6) _isDraggingPet = true;

                if (_isDraggingPet)
                {
                    e.Handled = true;
                    if (_forwardedExternalDrag)
                    {
                        if (PetDragHandoffMove != null) PetDragHandoffMove(p);
                        return;
                    }
                    // Allow forcefully dragging pet outside its room anytime across any room edge!
                    if (p.X < 4 || p.X > w - 4 || p.Y < 4 || p.Y > h - 4)
                    {
                        IsPetOutside = true;
                        _forwardedExternalDrag = true;
                        _petYOffset = 0;
                        _petInAir = false;
                        _birdOnSwing = false;
                        _birdRoomFlying = false;
                        _activity = PetActivity.Idle;
                        RebuildCareDock();
                        RefreshTopHud();
                        _scene.InvalidateVisual();
                        if (PetDragHandoffStart != null) PetDragHandoffStart(p);
                        return;
                    }
                    double dx = p.X - _lastDragPos.X;
                    double dy = p.Y - _lastDragPos.Y;
                    _dragVelX = dx * 0.03;
                    _dragVelY = dy * 0.03;
                    PetSpecies sp = State.GetSpecies();
                    double floorBaseY = h * 0.72 + h * 0.085;
                    _petX = Math.Max(0.05, Math.Min(0.95, p.X / w));
                    _catPerchTier = -1;
                    _targetCatTier = -1;
                    _birdOnSwing = false;
                    _birdRoomFlying = false;
                    if (sp == PetSpecies.Bird)
                    {
                        // Base anchor when free-dragging bird uses stand perch height -> compute direct offset to cursor!
                        double baseBirdY = GetBirdStandAnchorY(w, h, h * 0.72, Math.Max(0.42, Math.Min(1.55, Math.Min(w / 920.0, h / 560.0))));
                        _petYOffset = Math.Max(-(baseBirdY - 34), Math.Min(floorBaseY - baseBirdY, p.Y - baseBirdY));
                    }
                    else
                    {
                        _petYOffset = Math.Max(-(floorBaseY - 46), Math.Min(12, p.Y - floorBaseY));
                    }
                    if (Math.Abs(dx) > 1.2) _facingRight = dx > 0;
                    _targetX = _petX;
                    _petInAir = false;
                    _petVy = 0;
                    _lastDragPos = p;
                }
                return;
            }
            if (_isDraggingToy)
            {
                e.Handled = true;
                double dx = p.X - _lastDragPos.X;
                double dy = p.Y - _lastDragPos.Y;
                _toyX = Math.Max(0.09, Math.Min(0.89, p.X / w));
                _toyY = Math.Max(0.15, Math.Min(0.80, p.Y / h));
                _dragVelX = Math.Max(-0.9, Math.Min(0.9, dx / w * 26.0));
                _dragVelY = Math.Max(-0.9, Math.Min(0.9, dy / h * 26.0));
                _lastDragPos = p;
                return;
            }
            if (_isDraggingCord)
            {
                e.Handled = true;
                _cordPullBounce = Math.Min(1.0, Math.Abs(p.Y - _pointerDownPos.Y) / 48.0);
            }
        }

        private void OnSceneMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_pointerDownOnPet)
            {
                e.Handled = true;
                bool wasDrag = _isDraggingPet;
                bool wasExt = _forwardedExternalDrag;
                _pointerDownOnPet = false;
                _isDraggingPet = false;
                _forwardedExternalDrag = false;
                _scene.ReleaseMouseCapture();
                if (wasExt)
                {
                    if (PetDragHandoffEnd != null) PetDragHandoffEnd(e.GetPosition(_scene));
                }
                else if (!wasDrag) TriggerPetCuddle();
                else FinishPetDrop(e.GetPosition(_scene));
                return;
            }
            if (_isDraggingToy)
            {
                e.Handled = true;
                _isDraggingToy = false;
                _toyBouncing = true;
                _toyBounceCount = 0;
                _toyVx = Math.Max(-0.85, Math.Min(0.85, _dragVelX));
                _toyVy = Math.Max(-0.85, Math.Min(0.85, _dragVelY));
                _scene.ReleaseMouseCapture();
                return;
            }
            if (_isDraggingCord)
            {
                e.Handled = true;
                _isDraggingCord = false;
                _scene.ReleaseMouseCapture();
                TriggerToggleCurtain();
            }
        }

        private void OnSceneLostCapture(object sender, MouseEventArgs e)
        {
            if (_forwardedExternalDrag)
            {
                _pointerDownOnPet = false;
                _isDraggingPet = false;
                _forwardedExternalDrag = false;
                if (PetDragHandoffEnd != null) PetDragHandoffEnd(_lastDragPos);
                return;
            }
            if (_pointerDownOnPet || _isDraggingPet)
            {
                _pointerDownOnPet = false;
                _isDraggingPet = false;
                _petInAir = (_petYOffset < -2);
            }
            _isDraggingToy = false;
            _isDraggingCord = false;
        }

        private void FinishPetDrop(Point dropPt)
        {
            double w = Math.Max(100, _scene.ActualWidth);
            double h = Math.Max(100, _scene.ActualHeight);
            double floorY = h * 0.72;
            double groundY = floorY + (h - floorY) * 0.25;
            double s = Math.Max(0.42, Math.Min(1.55, Math.Min(w / 920.0, h / 560.0)));
            PetSpecies sp = State.GetSpecies();

            _targetX = _petX;
            _activity = PetActivity.Idle;
            _activityTimer = 3.2 + _rng.NextDouble() * 3.0;

            if (sp == PetSpecies.Cat && _petX >= 0.085 && _petX <= 0.235)
            {
                if (dropPt.Y < groundY - 108 * s) { _catPerchTier = 2; _targetCatTier = 2; _petX = 0.16; _targetX = 0.16; _petYOffset = 0; _petInAir = false; _landingSquash = 0.7; return; }
                if (dropPt.Y < groundY - 58 * s) { _catPerchTier = 1; _targetCatTier = 1; _petX = 0.178; _targetX = 0.178; _petYOffset = 0; _petInAir = false; _landingSquash = 0.7; return; }
                if (dropPt.Y < groundY - 18 * s) { _catPerchTier = 0; _targetCatTier = 0; _petX = 0.148; _targetX = 0.148; _petYOffset = 0; _petInAir = false; _landingSquash = 0.6; return; }
            }
            if (sp == PetSpecies.Bird)
            {
                // Snap softly to swing if dropped high over stand, or gently flutter down onto stand/floor!
                double standTopY;
                double bcx, bGroundY, standBarY, swingY, barHalfW;
                GetBirdStandMetrics(w, h, floorY, s, out bcx, out bGroundY, out standBarY, out swingY, out barHalfW);
                standTopY = swingY + 14 * s;
                if (Math.Abs(_petX - 0.165) < 0.085 && dropPt.Y < standTopY)
                {
                    _birdOnSwing = true;
                    _petX = 0.165;
                    _targetX = 0.165;
                    _petYOffset = 0;
                    _petInAir = false;
                    _landingSquash = 0.5;
                }
                else
                {
                    _birdOnSwing = false;
                    if (_petYOffset < -3 || _petYOffset > 3) { _petInAir = true; _petVy = 0; }
                    else { _petYOffset = 0; _petInAir = false; _landingSquash = 0.45; }
                }
                return;
            }
            _catPerchTier = -1;
            _targetCatTier = -1;
            if (_petYOffset < -3) { _petInAir = true; _petVy = 0; }
            else { _petYOffset = 0; _petInAir = false; _landingSquash = 0.65; SpawnBurst("dust", _petX, 0.80, 3); }
        }

        private StorybookPose MapPose()
        {
            if (_isDraggingPet) return StorybookPose.Dragging;
            if (_petInAir || _birdRoomFlying) return StorybookPose.Airborne;
            if (State.GetSpecies() == PetSpecies.Bird && (_activity == PetActivity.WalkingToGate ||
                ((_activity == PetActivity.Eating || _activity == PetActivity.Drinking) && Math.Abs(_targetX - _petX) > 0.04)))
                return StorybookPose.Airborne;
            switch (_activity)
            {
                case PetActivity.Walking:
                case PetActivity.WalkingToGate: return StorybookPose.Walking;
                case PetActivity.Sleeping: return StorybookPose.Sleeping;
                case PetActivity.Eating: return StorybookPose.Eating;
                case PetActivity.Drinking: return StorybookPose.Drinking;
                case PetActivity.Playing: return StorybookPose.Playing;
                case PetActivity.Sunbathing: return StorybookPose.Sunbathing;
                case PetActivity.Grooming: return StorybookPose.Grooming;
                case PetActivity.Stretching: return StorybookPose.Stretching;
                case PetActivity.Sniffing: return StorybookPose.Sniffing;
                case PetActivity.Curious: return StorybookPose.Curious;
                case PetActivity.MusicVibing: return StorybookPose.MusicVibing;
                case PetActivity.Kneading: return StorybookPose.Kneading;
                default: return StorybookPose.Idle;
            }
        }

        public override void OnFastTick()
        {
            DateTime nowUtc = DateTime.UtcNow;
            double dt = (nowUtc - _lastTickUtc).TotalSeconds;
            _lastTickUtc = nowUtc;
            if (dt < 0.008 || dt > 0.06 || double.IsNaN(dt) || double.IsInfinity(dt)) dt = 0.033;
            _animTime += dt;
            PetState st = State;
            PetSpecies sp = st.GetSpecies();

            if (_audio != null && Settings.PetReactToMusic)
            {
                float lvl, bass;
                _audio.SampleLevelAndBass(out lvl, out bass);
                _audioLevel = lvl;
                _smoothBass = _smoothBass * 0.72f + bass * 0.28f;
                if (bass - _prevBass > 0.16f && bass > 0.22f)
                    _beatPulse = Math.Min(1.2, _beatPulse + 0.65);
                _prevBass = bass;
            }
            else
            {
                _audioLevel = 0;
                _smoothBass *= 0.85f;
            }
            if (_beatPulse > 0.01) _beatPulse *= 0.86; else _beatPulse = 0;

            double targetMusic = IsMusicActive() ? 1.0 : 0.0;
            _musicEnergy += (targetMusic - _musicEnergy) * 0.08;

            _curtainAnim += ((st.CurtainOpen ? 1.0 : 0.0) - _curtainAnim) * 0.14;
            _gateAnim += ((st.GateOpen ? 1.0 : 0.0) - _gateAnim) * 0.16;
            if (_cordPullBounce > 0.005) _cordPullBounce *= 0.84; else _cordPullBounce = 0;
            if (_happyWiggle > 0.005) _happyWiggle *= 0.92; else _happyWiggle = 0;
            if (_landingSquash > 0.005) _landingSquash *= 0.82; else _landingSquash = 0;
            if (_zoomieBurst > 0.01) _zoomieBurst -= dt; else _zoomieBurst = 0;

            double goalIndent = (!IsPetOutside && (_activity == PetActivity.Sleeping || _activity == PetActivity.Kneading)) ? 1.0 : 0.0;
            _cushionIndent += (goalIndent - _cushionIndent) * 0.08;

            double pomAcc = -18.0 * _pomSwingPos - 2.6 * _pomSwingVel + Math.Sin(_animTime * 1.4) * 0.25;
            _pomSwingVel += pomAcc * dt;
            _pomSwingPos += _pomSwingVel * dt;

            double bsAcc = -14.0 * _birdSwingPos - 2.1 * _birdSwingVel + (IsMusicActive() ? Math.Sin(_animTime * 5.0) * _smoothBass * 2.4 : 0);
            _birdSwingVel += bsAcc * dt;
            _birdSwingPos += _birdSwingVel * dt;

            if (_popcornY < 0 || _popcornVy != 0)
            {
                _popcornY += _popcornVy * 14 * dt;
                _popcornVy += 10.5 * dt;
                if (_popcornY >= 0) { _popcornY = 0; _popcornVy = 0; _landingSquash = 0.6; }
            }

            if (_petInAir && !_isDraggingPet)
            {
                double grav = (sp == PetSpecies.Bird) ? 280.0 : 1150.0;
                _petVy += grav * dt;
                _petYOffset += _petVy * dt;
                if (_petVy >= 0 && _petYOffset >= 0)
                {
                    _petYOffset = 0;
                    if (sp != PetSpecies.Bird && _petVy > 220) { _petVy = -_petVy * 0.24; _landingSquash = 0.9; SpawnBurst("dust", _petX, 0.80, 4); }
                    else { _petVy = 0; _petInAir = false; _landingSquash = 0.45; }
                }
                else if (_petVy < 0 && _petYOffset <= 0 && Math.Abs(_petYOffset) < 6 && sp == PetSpecies.Bird)
                {
                    _petYOffset = 0;
                    _petVy = 0;
                    _petInAir = false;
                }
            }

            _blinkTimer -= dt;
            if (_blinkTimer <= 0) { _isBlinking = !_isBlinking; _blinkTimer = _isBlinking ? 0.13 : (2.3 + _rng.NextDouble() * 3.8); }
            _earTwitchTimer -= dt;
            if (_earTwitchTimer <= 0) { _earTwitchPulse = 1.0; _earTwitchTimer = 3.5 + _rng.NextDouble() * 5.5; }
            else _earTwitchPulse = 0;

            for (int i = 0; i < _drops.Count; i++)
            {
                _drops[i].Y += _drops[i].Speed * dt * (IsSnowing() ? 0.24 : 1.0);
                if (IsRaining()) _drops[i].X -= dt * 0.12;
                else if (IsSnowing()) _drops[i].X += Math.Sin(_animTime * 1.4 + i) * dt * 0.04;
                if (_drops[i].Y > 1.0) { _drops[i].Y = -0.05; _drops[i].X = _rng.NextDouble() * 1.15; }
                if (_drops[i].X < -0.1) _drops[i].X = 1.05;
            }
            for (int i = 0; i < _beads.Count; i++)
            {
                _beads[i].Y += _beads[i].Speed * dt;
                if (_beads[i].Y > 1.0) { _beads[i].Y = 0; _beads[i].X = _rng.NextDouble(); }
            }
            for (int i = 0; i < _motes.Count; i++)
            {
                _motes[i].X += Math.Sin(_animTime * 0.4 + _motes[i].Phase) * dt * 0.008;
                _motes[i].Y += _motes[i].Speed * dt * 0.4;
                if (_motes[i].Y > 1.0) { _motes[i].Y = 0; _motes[i].X = _rng.NextDouble(); }
            }

            if (_toyVisible && _toyBouncing && !_isDraggingToy)
            {
                double wRoom = Math.Max(100, _scene.ActualWidth);
                double hRoom = Math.Max(100, _scene.ActualHeight);
                double sRoom = Math.Max(0.42, Math.Min(1.55, Math.Min(wRoom / 920.0, hRoom / 560.0)));
                double groundNormY = (hRoom * 0.72 + (hRoom - hRoom * 0.72) * 0.25 - 13.5 * sRoom) / hRoom;

                // Semi-implicit Euler prevents perpetual energy gain on floor collisions!
                _toyVy += 1.65 * dt;
                _toyX += _toyVx * dt;
                _toyY += _toyVy * dt;
                _toySpin += (_toyVx * wRoom / Math.Max(8.0, 13.5 * sRoom)) * dt;
                if (_toySquash > 0.005) _toySquash *= Math.Pow(0.05, dt); else _toySquash = 0;

                if (_toyY >= groundNormY)
                {
                    _toyY = groundNormY;
                    if (Math.Abs(_toyVy) > 0.20 && _toyBounceCount < 6)
                    {
                        _toyBounceCount++;
                        _toySquash = Math.Min(0.85, Math.Abs(_toyVy) * 1.15);
                        _toyVy = -Math.Abs(_toyVy) * 0.56;
                        _toyVx *= 0.84;
                    }
                    else
                    {
                        _toyVy = 0;
                        _toyVx *= Math.Pow(0.18, dt);
                        if (Math.Abs(_toyVx) < 0.014) { _toyVx = 0; _toyBouncing = false; _toySquash = 0; _toyBounceCount = 0; }
                    }
                }
                if (_toyX < 0.06) { _toyX = 0.06; _toyVx = Math.Abs(_toyVx) * 0.72; _toySquash = 0.5; }
                if (_toyX > 0.88) { _toyX = 0.88; _toyVx = -Math.Abs(_toyVx) * 0.72; _toySquash = 0.5; }
            }
            else if (_toySquash > 0.005) _toySquash *= Math.Pow(0.05, dt);

            // Smooth random Bird flying & gliding inside its room!
            if (sp == PetSpecies.Bird && !IsPetOutside && !_isDraggingPet && _birdRoomFlying)
            {
                double dx = _birdFlyTargetX - _petX;
                double dy = _birdFlyTargetY - _birdFlyY;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 0.025)
                {
                    _birdRoomFlying = false;
                    _rig.BirdGliding = false;
                    _rig.BirdPitchDeg = 0;
                    if (Math.Abs(_petX - 0.165) < 0.09)
                    {
                        _petX = 0.165; _targetX = 0.165;
                        _birdOnSwing = (_birdFlyTargetY < 0.36);
                    }
                    _activity = PetActivity.Idle;
                    _activityTimer = 2.6 + _rng.NextDouble() * 3.0;
                }
                else
                {
                    double cruise = 0.28;
                    _birdFlyVx += ((dx / dist) * cruise - _birdFlyVx) * Math.Min(1.0, dt * 3.8);
                    _birdFlyVy += ((dy / dist) * cruise - _birdFlyVy) * Math.Min(1.0, dt * 3.8);
                    _birdGlideCycle += dt;
                    _petX += _birdFlyVx * dt;
                    _birdFlyY += (_birdFlyVy + Math.Sin(_birdGlideCycle * 2.4) * 0.03) * dt;
                    _petX = Math.Max(0.08, Math.Min(0.86, _petX));
                    _birdFlyY = Math.Max(0.16, Math.Min(0.76, _birdFlyY));
                    if (Math.Abs(_birdFlyVx) > 0.015) _facingRight = _birdFlyVx > 0;
                    _rig.BirdGliding = (_birdFlyVy > 0.02 || (Math.Sin(_birdGlideCycle * 2.1) > 0.2 && _birdFlyVy > -0.05));
                    double tgtPitch = Math.Max(-18, Math.Min(15, Math.Atan2(_birdFlyVy, Math.Max(0.08, Math.Abs(_birdFlyVx))) * 57.3));
                    _rig.BirdPitchDeg += (tgtPitch - _rig.BirdPitchDeg) * 0.16;
                }
                _prevPetXNorm = _petX;
            }
            else if (sp == PetSpecies.Bird && !IsPetOutside && !_isDraggingPet)
            {
                bool wingTrip = (_activity == PetActivity.WalkingToGate ||
                    ((_activity == PetActivity.Eating || _activity == PetActivity.Drinking) && Math.Abs(_targetX - _petX) > 0.04));
                if (wingTrip)
                {
                    _rig.BirdGliding = (_petX > 0.30 && _activity != PetActivity.WalkingToGate);
                    _rig.BirdPitchDeg = (_activity == PetActivity.WalkingToGate) ? -4 : (_petX > 0.30 ? 8 : -10);
                }
                else
                {
                    _rig.BirdGliding = false;
                    _rig.BirdPitchDeg *= 0.8;
                }
            }

            if (!IsPetOutside && !_isDraggingPet && !_petInAir && !_birdRoomFlying)
            {
                // Keep bird centered squarely on the wooden swing bar when swinging!
                if (sp == PetSpecies.Bird && _birdOnSwing && _activity != PetActivity.WalkingToGate)
                {
                    _petX = 0.165;
                    _targetX = 0.165;
                }
                else if (sp == PetSpecies.Bird && _activity != PetActivity.WalkingToGate && _activity != PetActivity.Eating && _activity != PetActivity.Drinking)
                {
                    _targetX = Math.Max(0.115, Math.Min(0.215, _targetX));
                    if (_petX <= 0.215) _petX = Math.Max(0.115, _petX);
                }

                double moveSpeed = (_activity == PetActivity.Playing) ? (_zoomieBurst > 0 ? 0.28 : 0.17) : 0.092;
                if (sp == PetSpecies.GuineaPig) moveSpeed *= 0.62;
                else if (sp == PetSpecies.Dog) moveSpeed *= 0.92;
                else if (sp == PetSpecies.Bird) moveSpeed *= (_activity == PetActivity.WalkingToGate || _activity == PetActivity.Eating || _activity == PetActivity.Drinking ? 1.85 : 0.56);

                double diff = _targetX - _petX;
                if (Math.Abs(diff) > 0.005)
                {
                    if (sp == PetSpecies.Cat && _catPerchTier >= 0 && Math.Abs(_targetX - 0.165) > 0.08)
                    {
                        _catPerchTier = -1;
                        _landingSquash = 0.55;
                    }
                    double step = Math.Sign(diff) * Math.Min(Math.Abs(diff), moveSpeed * dt);
                    _petX += step;
                    _facingRight = diff > 0;
                }
                else
                {
                    if (_activity == PetActivity.WalkingToGate)
                    {
                        if (Settings.PetFreeRoam && st.GateOpen)
                        {
                            _exitFade = Math.Max(0.0, _exitFade - dt * 2.8);
                            if (_exitFade <= 0.02)
                            {
                                IsPetOutside = true;
                                _activity = PetActivity.Idle;
                                _exitFade = 1.0;
                                RebuildCareDock();
                                RefreshTopHud();
                                if (PetRequestedExit != null) PetRequestedExit(sp, GateNormY);
                            }
                        }
                        else
                        {
                            _exitFade = 1.0;
                            _activity = PetActivity.Idle;
                        }
                    }
                    else
                    {
                        if (sp == PetSpecies.Cat && _targetCatTier >= 0 && Math.Abs(_petX - 0.165) < 0.04)
                            _catPerchTier = _targetCatTier;

                        if (_activity == PetActivity.Eating && Math.Abs(_petX - GetFoodBowlX(sp)) < 0.055)
                        {
                            _facingRight = (GetFoodBowlX(sp) >= _petX);
                            _eatSipTick += dt;
                            if (st.FoodBowlLevel > 0.5)
                            {
                                double take = Math.Min(st.FoodBowlLevel, 6.5 * dt);
                                st.FoodBowlLevel = Math.Max(0, st.FoodBowlLevel - take);
                                st.Hunger = Math.Min(100, st.Hunger + take * 1.15);
                                st.Happiness = Math.Min(100, st.Happiness + take * 0.15);
                                if (_eatSipTick > 0.55) { _eatSipTick = 0; SpawnBurst("crumb", GetFoodBowlX(sp), 0.75, 2); }
                            }
                            else _activityTimer = Math.Min(_activityTimer, 0.2);
                        }
                        else if (_activity == PetActivity.Drinking && Math.Abs(_petX - GetWaterBowlX(sp)) < 0.055)
                        {
                            _facingRight = (GetWaterBowlX(sp) >= _petX);
                            _eatSipTick += dt;
                            if (st.WaterBowlLevel > 0.5)
                            {
                                double take = Math.Min(st.WaterBowlLevel, 8.0 * dt);
                                st.WaterBowlLevel = Math.Max(0, st.WaterBowlLevel - take);
                                st.Thirst = Math.Min(100, st.Thirst + take * 1.25);
                                if (_eatSipTick > 0.6) { _eatSipTick = 0; SpawnBurst("ripple", GetWaterBowlX(sp), 0.76, 1); }
                            }
                            else _activityTimer = Math.Min(_activityTimer, 0.2);
                        }
                        else if (_activity == PetActivity.Playing && _toyVisible && Math.Abs(_petX - _toyX) < 0.075 && sp != PetSpecies.Bird && !_toyBouncing)
                        {
                            if (_rng.NextDouble() < 0.055)
                            {
                                _toyBouncing = true;
                                _toyVx = (_petX < 0.45 ? 1 : -1) * (0.16 + _rng.NextDouble() * 0.14);
                                _toyVy = -0.22 - _rng.NextDouble() * 0.08;
                                _targetX = Math.Max(0.14, Math.Min(0.80, _toyX + _toyVx * 0.6));
                                st.Happiness = Math.Min(100, st.Happiness + 2.5);
                                SpawnBurst("spark", _toyX, _toyY, 2);
                            }
                        }
                        else if (_activity == PetActivity.Playing && sp == PetSpecies.Cat && Math.Abs(_petX - 0.205) < 0.06 && _rng.NextDouble() < 0.05)
                        {
                            _pomSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 5.8;
                        }
                    }
                }

                if (_activity == PetActivity.Sleeping && _rng.NextDouble() < 0.025)
                    SpawnBurst("z", _petX + (_facingRight ? 0.02 : -0.02), Math.Max(0.10, _petAnchorYNorm - 0.09), 1);
                if (IsMusicActive() && _activity != PetActivity.Sleeping && _rng.NextDouble() < (0.015 + _smoothBass * 0.045))
                    SpawnBurst("note", _petX + 0.015, Math.Max(0.10, _petAnchorYNorm - 0.10), 1);
                if (IsMusicActive() && _beatPulse > 0.5 && _rng.NextDouble() < 0.08 && _hitSpeaker.Width > 4 && _scene.ActualWidth > 10)
                    SpawnBurst("note", (_hitSpeaker.X + _hitSpeaker.Width * 0.5) / _scene.ActualWidth, _hitSpeaker.Y / _scene.ActualHeight, 1);

                if (_activity != PetActivity.WalkingToGate)
                {
                    _activityTimer -= dt;
                    if (_activityTimer <= 0) PickNextAutonomousActivity();
                }

                double velX = (_petX - _prevPetXNorm) / dt * Math.Max(400, _scene.ActualWidth);
                _prevPetXNorm = _petX;
                double s = Math.Max(0.42, Math.Min(1.55, Math.Min(Math.Max(80, _scene.ActualWidth) / 920.0, Math.Max(70, _scene.ActualHeight) / 560.0)));
                double targetTilt = (_activity == PetActivity.Curious) ? ((_lastCursorNormX >= _petX ? 1 : -1) * 9.0)
                    : (IsMusicActive() && _activity != PetActivity.Sleeping ? Math.Sin(_animTime * 4.5) * 6.0 * (0.4 + _smoothBass) : 0);
                _rig.LookX = Math.Max(-1, Math.Min(1, (_lastCursorNormX - _petX) * 4.0));
                _rig.LookY = Math.Max(-1, Math.Min(1, (_lastCursorNormY - _petAnchorYNorm) * 4.0));
                _rig.StepSecondaryPhysics(dt, sp, MapPose(), _facingRight, s * 1.24, velX, _petVy, _animTime, _musicEnergy, _smoothBass, targetTilt, _earTwitchPulse);
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle pt = _particles[i];
                pt.Life += dt;
                if (pt.Life >= pt.MaxLife) { _particles.RemoveAt(i); continue; }
                pt.X += pt.Vx * dt;
                pt.Y += pt.Vy * dt;
                if (pt.Kind == "crumb" || pt.Kind == "drop") pt.Vy += 0.28 * dt;
                if (pt.Kind == "mist") pt.Vy += 0.08 * dt;
            }

            _lastDecayTick += dt;
            if (_lastDecayTick >= 10.0) { _lastDecayTick = 0; TickStats(10.0); RefreshTopHud(); }
            _lastSaveTick += dt;
            if (_lastSaveTick >= 90.0) { _lastSaveTick = 0; st.LastUpdatedUtc = DateTime.UtcNow.ToString("o"); if (_saveSettingsCallback != null) _saveSettingsCallback(); }

            _scene.InvalidateVisual();
        }

        private void PickNextAutonomousActivity()
        {
            PetState st = State;
            PetSpecies sp = st.GetSpecies();
            bool day = IsDaytime();
            _targetCatTier = -1;
            _eatSipTick = 0;
            _exitFade = 1.0;

            // Optional autonomous stroll out through the open gate!
            if (Settings.PetFreeRoam && st.GateOpen && !IsPetOutside && _rng.NextDouble() < 0.34)
            {
                _activity = PetActivity.WalkingToGate;
                _targetX = 0.905;
                _activityTimer = 9.0;
                RebuildCareDock();
                return;
            }

            if (st.FoodBowlLevel > 6 && (st.Hunger < 70 || (st.Hunger < 92 && _rng.NextDouble() < 0.16)))
            {
                _activity = PetActivity.Eating;
                _birdOnSwing = false;
                _birdRoomFlying = false;
                _targetX = GetFoodBowlX(sp);
                _activityTimer = 5.5 + _rng.NextDouble() * 2.5;
                RebuildCareDock();
                return;
            }
            if (st.WaterBowlLevel > 6 && (st.Thirst < 70 || (st.Thirst < 92 && _rng.NextDouble() < 0.15)))
            {
                _activity = PetActivity.Drinking;
                _birdOnSwing = false;
                _birdRoomFlying = false;
                _targetX = GetWaterBowlX(sp);
                _activityTimer = 4.6 + _rng.NextDouble() * 2.0;
                RebuildCareDock();
                return;
            }
            // Random flying & gliding across the room for Bird (just like others randomly walk!)
            if (sp == PetSpecies.Bird && _rng.NextDouble() < 0.44)
            {
                _birdOnSwing = false;
                _birdRoomFlying = true;
                _birdFlyY = _petAnchorYNorm;
                _birdFlyVx = 0;
                _birdFlyVy = -0.08;
                _birdGlideCycle = 0;
                double pickSpot = _rng.NextDouble();
                if (pickSpot < 0.25) { _birdFlyTargetX = 0.165; _birdFlyTargetY = 0.30; }       // swing area
                else if (pickSpot < 0.48) { _birdFlyTargetX = 0.165; _birdFlyTargetY = 0.56; }  // stand bar
                else if (pickSpot < 0.72) { _birdFlyTargetX = 0.32 + _rng.NextDouble() * 0.24; _birdFlyTargetY = 0.22 + _rng.NextDouble() * 0.20; } // across window sky
                else { _birdFlyTargetX = 0.62 + _rng.NextDouble() * 0.18; _birdFlyTargetY = 0.24 + _rng.NextDouble() * 0.28; } // over lamp/picture
                _activity = PetActivity.Walking;
                _activityTimer = 6.0;
                RebuildCareDock();
                return;
            }
            if (IsMusicActive() && _activity != PetActivity.Sleeping && _rng.NextDouble() < 0.45)
            {
                _activity = PetActivity.MusicVibing;
                _targetX = (sp == PetSpecies.Bird) ? 0.165 : (0.33 + _rng.NextDouble() * 0.25);
                if (sp == PetSpecies.Bird) _birdOnSwing = (_rng.NextDouble() < 0.55);
                _activityTimer = 6.5 + _rng.NextDouble() * 4.0;
                RebuildCareDock();
                return;
            }
            if (st.Energy < 34 || (!day && !st.LampOn && _rng.NextDouble() < 0.6))
            {
                _activity = PetActivity.Sleeping;
                if (sp == PetSpecies.Cat)
                {
                    double pick = _rng.NextDouble();
                    if (pick < 0.45) { _targetX = 0.16; _targetCatTier = 2; }
                    else if (pick < 0.72) { _targetX = 0.148; _targetCatTier = 0; }
                    else { _targetX = 0.52; _targetCatTier = -1; }
                }
                else if (sp == PetSpecies.Bird) { _targetX = 0.165; _birdOnSwing = (_rng.NextDouble() < 0.35); }
                else { _targetX = (_rng.NextDouble() < 0.68) ? GetBedHomeX(sp) : 0.52; }
                _activityTimer = 14.0 + _rng.NextDouble() * 10.0;
                RebuildCareDock();
                return;
            }
            if (day && st.CurtainOpen && _rng.NextDouble() < 0.28)
            {
                _activity = PetActivity.Sunbathing;
                _targetX = (sp == PetSpecies.Bird) ? 0.165 : (0.32 + _rng.NextDouble() * 0.16);
                _activityTimer = 8.0 + _rng.NextDouble() * 6.0;
                RebuildCareDock();
                return;
            }
            if (st.Energy > 45 && _rng.NextDouble() < 0.22)
            {
                _activity = PetActivity.Playing;
                if (sp == PetSpecies.Bird) { _targetX = 0.165; _birdOnSwing = true; _birdSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 4.5; }
                else if (sp == PetSpecies.Cat && _rng.NextDouble() < 0.35) { _targetX = 0.205; }
                else if (_toyVisible) { _targetX = _toyX; _zoomieBurst = (_rng.NextDouble() < 0.35) ? 2.5 : 0; }
                else { _targetX = 0.30 + _rng.NextDouble() * 0.32; }
                if (sp == PetSpecies.GuineaPig && _popcornY == 0) _popcornVy = -1.8;
                _activityTimer = 5.5 + _rng.NextDouble() * 3.5;
                RebuildCareDock();
                return;
            }

            double r = _rng.NextDouble();
            if (r < 0.15) { _activity = PetActivity.Grooming; _activityTimer = 4.2 + _rng.NextDouble() * 2.5; }
            else if (r < 0.24 && sp == PetSpecies.Cat) { _activity = PetActivity.Kneading; _targetX = 0.52; _activityTimer = 4.5 + _rng.NextDouble() * 2.0; }
            else if (r < 0.35 && sp != PetSpecies.Bird) { _activity = PetActivity.Stretching; _activityTimer = 3.0 + _rng.NextDouble() * 1.4; }
            else if (r < 0.48 && sp != PetSpecies.Bird) { _activity = PetActivity.Sniffing; _targetX = 0.26 + _rng.NextDouble() * 0.42; _activityTimer = 4.0 + _rng.NextDouble() * 2.5; }
            else if (r < 0.62) { _activity = PetActivity.Curious; _facingRight = _lastCursorNormX >= _petX; _activityTimer = 2.8 + _rng.NextDouble() * 2.0; }
            else if (r < 0.82)
            {
                _activity = PetActivity.Walking;
                if (sp == PetSpecies.Bird) { _birdOnSwing = (_rng.NextDouble() < 0.35); _targetX = _birdOnSwing ? 0.165 : (0.12 + _rng.NextDouble() * 0.09); }
                else { _targetX = 0.25 + _rng.NextDouble() * 0.46; }
                _activityTimer = 4.5 + _rng.NextDouble() * 3.5;
            }
            else { _activity = PetActivity.Idle; _activityTimer = 3.2 + _rng.NextDouble() * 3.0; }
            RebuildCareDock();
        }

        private void TickStats(double seconds)
        {
            PetState st = State;
            double hrs = seconds / 3600.0;
            bool sunActive = st.CurtainOpen && IsDaytime();

            if (Settings.PetAutoCare)
            {
                st.Hunger = Math.Min(100, Math.Max(82, st.Hunger + hrs * 15));
                st.Thirst = Math.Min(100, Math.Max(82, st.Thirst + hrs * 15));
                st.Happiness = Math.Min(100, Math.Max(85, st.Happiness + hrs * 15));
                st.Energy = Math.Min(100, Math.Max(80, st.Energy + hrs * 15));
                st.Sunlight = Math.Min(100, Math.Max(78, st.Sunlight + (sunActive ? 14 : 6) * hrs));
                st.FoodBowlLevel = Math.Max(st.FoodBowlLevel, 60);
                st.WaterBowlLevel = Math.Max(st.WaterBowlLevel, 60);
            }
            else
            {
                st.Hunger = Math.Max(18, st.Hunger - hrs * 1.9);
                st.Thirst = Math.Max(18, st.Thirst - hrs * 2.3);
                st.Happiness = Math.Max(20, st.Happiness - hrs * (sunActive ? 0.5 : 1.4));
                if (_activity == PetActivity.Sleeping) st.Energy = Math.Min(100, st.Energy + hrs * 20.0);
                else if (_activity == PetActivity.Playing) st.Energy = Math.Max(20, st.Energy - hrs * 3.8);
                else st.Energy = Math.Max(22, st.Energy - hrs * 1.2);

                if (sunActive) { st.Sunlight = Math.Min(100, st.Sunlight + hrs * 24.0); st.PlantGrowth = Math.Min(100, st.PlantGrowth + hrs * 3.0); }
                else st.Sunlight = Math.Max(20, st.Sunlight - hrs * 0.9);
            }
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
        }

        private static Brush Solid(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static Brush AlphaBrush(Color c, byte a) { SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }

        private sealed class PetSceneCanvas : FrameworkElement
        {
            private readonly PetWidget _o;
            public PetSceneCanvas(PetWidget owner) { _o = owner; Cursor = Cursors.Hand; }

            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth;
                double h = ActualHeight;
                if (w < 80 || h < 70) return;

                ThemePalette th = _o.Theme;
                PetState st = _o.State;
                PetSpecies sp = st.GetSpecies();
                double floorY = h * 0.72;
                double groundY = floorY + (h - floorY) * 0.25;
                double s = Math.Max(0.42, Math.Min(1.55, Math.Min(w / 920.0, h / 560.0)));

                // 1. Soft Storybook Textured Wall & Wood Plank Floor
                Color wallTop = PetRenderer.Blend(th.Background, th.Surface, 0.76);
                Color wallBot = PetRenderer.Blend(th.Background, th.Surface, 0.44);
                dc.DrawRectangle(new LinearGradientBrush(wallTop, wallBot, 90), null, new Rect(0, 0, w, floorY));

                Color floorTop = PetRenderer.Blend(th.Background, th.FlipCardEdge, 0.52);
                Color floorBot = PetRenderer.Blend(th.Background, th.Surface, 0.24);
                dc.DrawRectangle(new LinearGradientBrush(floorTop, floorBot, 90), null, new Rect(0, floorY, w, h - floorY));

                // Subtle plank seams & vertical staggered joints
                Pen plankPen = new Pen(AlphaBrush(th.Border, 108), 1.0);
                Pen grainPen = new Pen(AlphaBrush(th.TextMuted, 16), 0.9);
                for (int i = 1; i <= 4; i++)
                {
                    double py = floorY + (h - floorY) * (i * 0.21);
                    dc.DrawLine(plankPen, new Point(0, py), new Point(w, py));
                    double jointX = ((i * 217) % 100) / 100.0 * w;
                    dc.DrawLine(plankPen, new Point(jointX, py - (h - floorY) * 0.21), new Point(jointX, py));
                    dc.DrawLine(grainPen, new Point(w * 0.08 * i, py - 6), new Point(w * (0.08 * i + 0.14), py - 6));
                }

                // Baseboard molding + soft top highlight
                dc.DrawRectangle(Solid(PetRenderer.Blend(th.Background, th.Border, 0.78)), null, new Rect(0, floorY - 7 * s, w, 8 * s));
                dc.DrawLine(new Pen(AlphaBrush(th.TextMuted, 42), 1.0), new Point(0, floorY - 7 * s), new Point(w, floorY - 7 * s));

                // 2. Minimal Framed Wall Art
                DrawWallArt(dc, w * 0.64, h * 0.20, w * 0.088, h * 0.16, th, s);

                // 3. Window + Dynamic Sky + Condensation/Rain/Stars + Curtains + Pull Cord + Branching Plant
                Rect winRect = new Rect(w * 0.27, h * 0.13, w * 0.29, h * 0.37);
                _o._hitWindow = winRect;
                DrawWindowAndCurtains(dc, winRect, th, st, s, w, h, floorY);

                // 4. Interactive Arched Wooden Pet Gate / Door (right wall!)
                DrawPetGate(dc, w * 0.915, floorY, groundY, th, st, s);

                // 5. Layered Woven Rug with Fringe & Stitched Throw Pillow
                double rugW = w * 0.33;
                double rugH = Math.Max(18, h * 0.09);
                Rect rugRect = new Rect(w * 0.275, floorY + h * 0.06, rugW, rugH);
                Point rc = new Point(rugRect.X + rugRect.Width / 2, rugRect.Y + rugRect.Height / 2);
                // Soft fringe edges
                Pen fringeP = new Pen(AlphaBrush(th.TextMuted, 60), Math.Max(1.0, 1.4 * s));
                for (int fi = -3; fi <= 3; fi++)
                {
                    double fy = rc.Y + fi * (rugH * 0.09);
                    dc.DrawLine(fringeP, new Point(rugRect.X - 6 * s, fy), new Point(rugRect.X + 4 * s, fy));
                    dc.DrawLine(fringeP, new Point(rugRect.Right - 4 * s, fy), new Point(rugRect.Right + 6 * s, fy));
                }
                dc.DrawEllipse(AlphaBrush(PetRenderer.Blend(th.Surface, th.AccentDim, 0.78), 192), new Pen(AlphaBrush(th.Border, 155), 1.3), rc, rugRect.Width / 2, rugRect.Height / 2);
                dc.DrawEllipse(null, new Pen(AlphaBrush(th.Accent, 55), 1.1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, rc, rugRect.Width * 0.43, rugRect.Height * 0.38);

                // Cozy stitched throw pillow (compresses under pet weight!)
                double pxP = w * 0.52;
                double pIndent = (Math.Abs(_o._petX - 0.52) < 0.06) ? _o._cushionIndent * 3.5 * s : 0;
                double pyP = groundY - 4 * s + pIndent;
                dc.DrawEllipse(AlphaBrush(Colors.Black, 48), null, new Point(pxP, groundY + 1 * s), 25 * s, 5 * s);
                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(th.SurfaceHover, th.AccentDim, 0.72)), new Pen(Solid(th.Border), 1.1), new Rect(pxP - 25 * s, pyP - 10 * s, 50 * s, 16 * s - pIndent * 0.5), 8 * s, 8 * s);
                dc.DrawEllipse(AlphaBrush(th.Accent, 115), null, new Point(pxP, pyP - 2 * s), 3.0 * s, 2.0 * s);

                // 6. Vintage Corner Speaker (bass-pulsing!)
                DrawSpeaker(dc, w * 0.745, groundY, th, s);

                // 7. Curved Swan-Neck Floor Lamp (ambient floor light cone!)
                DrawFloorLamp(dc, w * 0.825, groundY, th, st.LampOn, s);

                // 8. Clickable Watering Can
                DrawWateringCan(dc, w * 0.258, groundY, th, s);

                // 9. Ceramic Food & Water Bowls
                DrawBowls(dc, w, floorY + h * 0.075, sp, st, th, s);

                // 10. Dedicated Species Furniture (Cat tree, Dog bed + bone, Bird cage + swing + door hatch, Hideout, Nest)
                DrawSpeciesFurniture(dc, sp, w, floorY, th, s);

                // 11. Resting / tossed / draggable Toy (bigger realistic ball + drag stays glued to cursor!)
                if (_o._toyVisible && sp != PetSpecies.Bird)
                {
                    double toyR = 13.5 * s;
                    double ty = (_o._toyBouncing || _o._isDraggingToy) ? (h * _o._toyY) : (groundY - toyR);
                    // Soft floor shadow directly underneath ball shrinking with altitude
                    double altFrac = Math.Max(0.28, Math.Min(1.0, 1.0 - Math.Max(0, (groundY - toyR) - ty) / 220.0));
                    dc.DrawEllipse(AlphaBrush(Colors.Black, (byte)(68 * altFrac)), null, new Point(w * _o._toyX, groundY + 1.5 * s), toyR * 0.95 * altFrac, 4.2 * s * altFrac);
                    DrawToy(dc, w * _o._toyX, ty, sp, th, s, toyR);
                }
                else
                    _o._hitToy = Rect.Empty;

                // 12. Pet (drawn via Soft Storybook 2D PetRenderer!)
                if (!_o.IsPetOutside)
                {
                    double petPx = w * _o._petX;
                    // When bird is perched on the swing, lock X squarely to the swinging wooden bar!
                    if (sp == PetSpecies.Bird && _o._birdOnSwing && !_o._isDraggingPet && _o._activity != PetActivity.WalkingToGate)
                    {
                        double swDisp = Math.Sin(_o._birdSwingPos) * 14 * s;
                        petPx = w * 0.165 + swDisp;
                    }
                    double basePetPy = GetPetAnchorY(sp, w, h, floorY, s);
                    double drawPetPy = basePetPy + _o._petYOffset + _o._popcornY * s;
                    _o._petAnchorYNorm = drawPetPy / Math.Max(1.0, h);
                    _o._hitPet = new Rect(petPx - 58 * s, drawPetPy - 74 * s, 116 * s, 90 * s);

                    dc.PushOpacity(_o._exitFade);
                    if (sp != PetSpecies.Bird)
                    {
                        double liftFactor = Math.Max(0.32, 1.0 - Math.Abs(_o._petYOffset) / 220.0);
                        dc.DrawEllipse(AlphaBrush(Colors.Black, (byte)(72 * liftFactor)), null, new Point(petPx, basePetPy + 4 * s), 32 * s * liftFactor, 6.5 * s * liftFactor);
                    }

                    bool day = _o.IsDaytime();
                    double rimAlpha = (st.CurtainOpen && day) ? 0.85 : (st.LampOn ? 0.55 : 0.15);
                    Color rimColor = (st.CurtainOpen && day)
                        ? PetRenderer.NightSafe(th, _o.IsGoldenHour() ? Color.FromRgb(236, 178, 114) : Color.FromRgb(238, 222, 182))
                        : PetRenderer.NightSafe(th, Color.FromRgb(232, 188, 122));

                    double squashX = 1.0 + _o._landingSquash * 0.14 - (_o._isDraggingPet ? 0.08 : 0);
                    double squashY = 1.0 - _o._landingSquash * 0.12 + (_o._isDraggingPet ? 0.11 : 0);
                    double dragSway = _o._isDraggingPet ? Math.Sin(_o._animTime * 10.0) * 6.0 : 0;

                    PetRenderer.DrawPet(
                        dc, sp, _o._rig, th, st, _o.MapPose(),
                        petPx, drawPetPy, s * 1.24, _o._facingRight,
                        _o._animTime, _o._musicEnergy, _o._smoothBass, _o._beatPulse,
                        _o._isBlinking, squashX, squashY, dragSway, rimAlpha, rimColor);

                    if (!_o._isDraggingPet)
                        DrawMoodBubble(dc, petPx, drawPetPy - 74 * s, th, st, s);
                    dc.Pop();
                }
                else
                {
                    _o._hitPet = Rect.Empty;
                }

                // 13. Floating Particles
                DrawParticles(dc, w, h, th, s);
            }

            private static StreamGeometry MakeArchDoorGeo(double left, double top, double w, double h)
            {
                double archH = Math.Min(h * 0.42, w * 0.5);
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(left, top + h), true, true);
                    ctx.LineTo(new Point(left, top + archH), true, false);
                    ctx.BezierTo(
                        new Point(left, top),
                        new Point(left + w, top),
                        new Point(left + w, top + archH),
                        true, false);
                    ctx.LineTo(new Point(left + w, top + h), true, false);
                }
                g.Freeze();
                return g;
            }

            private void DrawPetGate(DrawingContext dc, double cx, double floorY, double groundY, ThemePalette th, PetState st, double s)
            {
                double dw = 50 * s;
                double dh = 74 * s;
                double bottomY = floorY + 2 * s;
                double topY = bottomY - dh;
                Rect frame = new Rect(cx - dw / 2, topY, dw, dh);
                _o._hitGate = new Rect(frame.X - 10 * s, frame.Y - 10 * s, frame.Width + 20 * s, frame.Height + 24 * s);

                Color trimC = PetRenderer.Blend(th.Surface, th.FlipCardEdge, 0.85);
                Color woodC = PetRenderer.NightSafe(th, Color.FromRgb(94, 70, 52));
                Color darkHall = PetRenderer.Blend(th.Background, Colors.Black, 0.48);

                // Flat-bottomed arched wooden casing seated directly on baseboard / floor!
                StreamGeometry casingGeo = MakeArchDoorGeo(frame.X - 5 * s, frame.Y - 5 * s, frame.Width + 10 * s, frame.Height + 5 * s);
                dc.DrawGeometry(Solid(trimC), new Pen(Solid(th.Border), 1.3), casingGeo);

                // Dark hallway doorway opening
                StreamGeometry holeGeo = MakeArchDoorGeo(frame.X, frame.Y, frame.Width, frame.Height);
                dc.DrawGeometry(Solid(darkHall), null, holeGeo);

                // Soft glow threshold sliver when gate is open
                double openF = Math.Max(0.0, Math.Min(1.0, _o._gateAnim));
                if (openF > 0.08)
                {
                    StreamGeometry light = new StreamGeometry();
                    using (StreamGeometryContext ctx = light.Open())
                    {
                        ctx.BeginFigure(new Point(frame.X + 2 * s, bottomY), true, true);
                        ctx.LineTo(new Point(frame.Right - 2 * s, bottomY), true, false);
                        ctx.LineTo(new Point(frame.Right + 12 * s, groundY + 4 * s), true, false);
                        ctx.LineTo(new Point(frame.X - 20 * s, groundY + 4 * s), true, false);
                    }
                    light.Freeze();
                    dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb((byte)(openF * 34), th.Accent.R, th.Accent.G, th.Accent.B), Color.FromArgb(0, th.Accent.R, th.Accent.G, th.Accent.B), 90), null, light);
                }

                // Swinging flat-bottomed arched wooden door leaf hinged on left
                double leafW = Math.Max(5.5 * s, frame.Width * (1.0 - openF * 0.78));
                StreamGeometry leafGeo = MakeArchDoorGeo(frame.X, frame.Y, leafW, frame.Height);
                dc.DrawGeometry(new LinearGradientBrush(woodC, PetRenderer.Blend(woodC, th.Background, 0.35), 90), new Pen(Solid(th.Border), 1.1), leafGeo);

                if (leafW > 20 * s)
                {
                    dc.DrawRoundedRectangle(null, new Pen(AlphaBrush(th.Background, 115), 1.0), new Rect(frame.X + 6 * s, frame.Y + 28 * s, leafW - 12 * s, frame.Height - 36 * s), 3 * s, 3 * s);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(frame.X + leafW - 8 * s, frame.Y + frame.Height * 0.56), 2.8 * s, 2.8 * s);
                    dc.DrawEllipse(AlphaBrush(th.Accent, 130), null, new Point(frame.X + leafW * 0.5, frame.Y + 17 * s), 3.4 * s, 3.4 * s);
                }

                // Subtle wooden threshold sill plank resting flush on floor line
                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(trimC, th.AccentDim, 0.4)), new Pen(Solid(th.Border), 1.0), new Rect(frame.X - 8 * s, bottomY - 1 * s, frame.Width + 16 * s, Math.Max(4.5, 6 * s)), 2 * s, 2 * s);
            }

            private double GetPetAnchorY(PetSpecies sp, double w, double h, double floorY, double s)
            {
                double ps = s * 1.24;
                double groundY = floorY + (h - floorY) * 0.25;
                if (sp == PetSpecies.Bird)
                {
                    if (_o._birdRoomFlying)
                        return h * _o._birdFlyY;
                    if (_o._activity == PetActivity.WalkingToGate)
                        return h * 0.66 - Math.Sin(_o._animTime * 18.0) * 6 * s;
                    if (_o._isDraggingPet)
                        return GetBirdStandAnchorY(w, h, floorY, s);
                    // Smoothly fly down to the floor mat bowls when eating/drinking!
                    if (_o._petX > 0.38 && (_o._activity == PetActivity.Eating || _o._activity == PetActivity.Drinking))
                        return floorY + h * 0.085 - 12.5 * ps;
                    double cx, gy, barY, swY, hw;
                    GetBirdStandMetrics(w, h, floorY, s, out cx, out gy, out barY, out swY, out hw);
                    if (_o._birdOnSwing)
                        return swY - 12.2 * ps + Math.Abs(_o._birdSwingPos) * 2.2 * s;
                    // Smooth parabolic flight arc between stand and floor bowls
                    double tFloor = Math.Max(0.0, Math.Min(1.0, (_o._petX - 0.22) / 0.16));
                    if (tFloor > 0.01)
                    {
                        double standY = barY - 12.5 * ps;
                        double flY = floorY + h * 0.085 - 12.5 * ps;
                        return standY + (flY - standY) * tFloor - Math.Sin(tFloor * Math.PI) * 18 * s;
                    }
                    double hop = Math.Abs(Math.Sin(_o._animTime * 4.5)) * (_o._activity == PetActivity.Walking ? 6 * s : 1.2 * s);
                    return barY - 12.5 * ps - hop;
                }
                if (sp == PetSpecies.Cat && _o._catPerchTier >= 0)
                {
                    if (_o._catPerchTier == 2) return groundY - 138 * s;
                    if (_o._catPerchTier == 1) return groundY - 82 * s;
                    return groundY - 18 * s;
                }
                return floorY + h * 0.085;
            }

            private void DrawWallArt(DrawingContext dc, double x, double y, double aw, double ah, ThemePalette th, double s)
            {
                if (aw < 28) return;
                Rect r = new Rect(x, y, aw, ah);
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), Math.Max(1.5, 2.5 * s)), r, 4 * s, 4 * s);
                Rect inner = new Rect(x + 6 * s, y + 6 * s, Math.Max(4, aw - 12 * s), Math.Max(4, ah - 12 * s));
                dc.DrawRectangle(Solid(PetRenderer.Blend(th.Background, th.SurfaceHover, 0.7)), null, inner);
                double moonR = Math.Max(4, Math.Min(inner.Width, inner.Height) * 0.16);
                dc.DrawEllipse(AlphaBrush(th.Accent, 140), null, new Point(inner.X + inner.Width * 0.65, inner.Y + inner.Height * 0.32), moonR, moonR);

                StreamGeometry hill = new StreamGeometry();
                using (StreamGeometryContext ctx = hill.Open())
                {
                    ctx.BeginFigure(new Point(inner.X, inner.Bottom), true, true);
                    ctx.LineTo(new Point(inner.X + inner.Width * 0.32, inner.Y + inner.Height * 0.56), true, false);
                    ctx.LineTo(new Point(inner.X + inner.Width * 0.68, inner.Y + inner.Height * 0.74), true, false);
                    ctx.LineTo(new Point(inner.Right, inner.Y + inner.Height * 0.52), true, false);
                    ctx.LineTo(new Point(inner.Right, inner.Bottom), true, false);
                }
                hill.Freeze();
                dc.DrawGeometry(AlphaBrush(th.TextMuted, 75), null, hill);
            }

            private void DrawSpeaker(DrawingContext dc, double cx, double groundY, ThemePalette th, double s)
            {
                double sw = 36 * s;
                double sh = 50 * s;
                Rect r = new Rect(cx - sw / 2, groundY - sh, sw, sh);
                _o._hitSpeaker = new Rect(r.X - 6 * s, r.Y - 6 * s, r.Width + 12 * s, r.Height + 12 * s);
                if (_o._smoothBass > 0.12f)
                {
                    byte ga = (byte)Math.Min(75, _o._smoothBass * 75);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(ga, th.Accent.R, th.Accent.G, th.Accent.B), Color.FromArgb(0, th.Accent.R, th.Accent.G, th.Accent.B)), null, new Point(cx, groundY - sh * 0.48), sw * 1.45, sh * 0.9);
                }
                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(th.FlipCard, th.AccentDim, 0.38)), new Pen(Solid(th.Border), 1.3), r, 6 * s, 6 * s);
                dc.DrawEllipse(Solid(th.Background), new Pen(Solid(th.Border), 0.9), new Point(cx, r.Y + sh * 0.25), 5.0 * s, 5.0 * s);
                double pulse = 1.0 + _o._smoothBass * 0.18 + _o._beatPulse * 0.08;
                double wr = 10.5 * s * pulse;
                dc.DrawEllipse(Solid(th.Background), new Pen(AlphaBrush(th.TextMuted, 130), 1.1), new Point(cx, r.Y + sh * 0.66), wr, wr);
                dc.DrawEllipse(Solid(th.FlipCardEdge), null, new Point(cx, r.Y + sh * 0.66), 4.0 * s * pulse, 4.0 * s * pulse);
                dc.DrawEllipse(Solid(_o.IsMusicActive() ? th.Accent : th.TextMuted), null, new Point(cx + sw * 0.3, r.Y + 7 * s), 1.6 * s, 1.6 * s);
            }

            private void DrawWateringCan(DrawingContext dc, double cx, double groundY, ThemePalette th, double s)
            {
                Color canC = PetRenderer.NightSafe(th, Color.FromRgb(118, 146, 128));
                _o._hitCan = new Rect(cx - 16 * s, groundY - 26 * s, 32 * s, 28 * s);
                dc.DrawEllipse(AlphaBrush(Colors.Black, 48), null, new Point(cx, groundY + 1 * s), 12 * s, 3.2 * s);
                dc.DrawRoundedRectangle(Solid(canC), new Pen(AlphaBrush(th.Background, 140), 1.0), new Rect(cx - 9 * s, groundY - 15 * s, 16 * s, 14 * s), 3 * s, 3 * s);
                dc.DrawLine(new Pen(Solid(canC), Math.Max(2.0, 2.8 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(cx + 6 * s, groundY - 6 * s), new Point(cx + 15 * s, groundY - 16 * s));
                StreamGeometry hnd = new StreamGeometry();
                using (StreamGeometryContext ctx = hnd.Open())
                {
                    ctx.BeginFigure(new Point(cx - 9 * s, groundY - 13 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(cx - 16 * s, groundY - 8 * s), new Point(cx - 9 * s, groundY - 3 * s), true, false);
                }
                hnd.Freeze();
                dc.DrawGeometry(null, new Pen(Solid(canC), Math.Max(1.4, 2.0 * s)), hnd);
            }

            private static void SampleSkyPalette(double hour, out Color skyTop, out Color skyBot, out Color beamC, out double beamAlphaFrac, out double sunVis, out double moonVis, out double starVis)
            {
                // Continuous 24-hour sky keyframes (low-glare, calm Soft Storybook 2D tones!)
                double[] ks = new double[] { 0.0, 4.5, 5.75, 6.75, 9.0, 13.0, 16.0, 17.75, 19.0, 20.5, 24.0 };
                Color[] tops = new Color[]
                {
                    Color.FromRgb(9, 12, 22),   // 00:00 Midnight
                    Color.FromRgb(14, 17, 30),  // 04:30 Late night
                    Color.FromRgb(42, 36, 58),  // 05:45 Pre-dawn
                    Color.FromRgb(64, 72, 98),  // 06:45 Sunrise
                    Color.FromRgb(54, 82, 114), // 09:00 Morning
                    Color.FromRgb(60, 92, 122), // 13:00 Midday
                    Color.FromRgb(68, 86, 110), // 16:00 Late afternoon
                    Color.FromRgb(68, 52, 70),  // 17:45 Golden sunset
                    Color.FromRgb(32, 32, 54),  // 19:00 Twilight dusk
                    Color.FromRgb(12, 15, 26),  // 20:30 Night
                    Color.FromRgb(9, 12, 22)    // 24:00 Midnight
                };
                Color[] bots = new Color[]
                {
                    Color.FromRgb(20, 24, 36),   // 00:00
                    Color.FromRgb(32, 30, 46),   // 04:30
                    Color.FromRgb(108, 78, 86),  // 05:45
                    Color.FromRgb(186, 124, 88), // 06:45
                    Color.FromRgb(126, 148, 164),// 09:00
                    Color.FromRgb(142, 158, 168),// 13:00
                    Color.FromRgb(168, 140, 112),// 16:00
                    Color.FromRgb(184, 106, 78), // 17:45
                    Color.FromRgb(82, 62, 86),   // 19:00
                    Color.FromRgb(26, 28, 42),   // 20:30
                    Color.FromRgb(20, 24, 36)    // 24:00
                };
                Color[] beams = new Color[]
                {
                    Color.FromRgb(136, 152, 184), // 00:00 moon
                    Color.FromRgb(140, 150, 180), // 04:30
                    Color.FromRgb(188, 146, 134), // 05:45
                    Color.FromRgb(230, 168, 114), // 06:45 sunrise
                    Color.FromRgb(224, 212, 182), // 09:00 morning
                    Color.FromRgb(232, 222, 198), // 13:00 midday
                    Color.FromRgb(230, 188, 136), // 16:00 afternoon
                    Color.FromRgb(226, 146, 98),  // 17:45 sunset
                    Color.FromRgb(152, 132, 166), // 19:00 dusk
                    Color.FromRgb(136, 152, 184), // 20:30
                    Color.FromRgb(136, 152, 184)  // 24:00
                };
                double[] bAlpha = new double[] { 0.06, 0.06, 0.09, 0.17, 0.16, 0.15, 0.17, 0.19, 0.10, 0.06, 0.06 };
                double[] sVis   = new double[] { 0.0,  0.0,  0.15, 0.90, 1.0,  1.0,  1.0,  0.90, 0.10, 0.0,  0.0 };
                double[] mVis   = new double[] { 1.0,  0.95, 0.25, 0.0,  0.0,  0.0,  0.0,  0.05, 0.65, 1.0,  1.0 };
                double[] stVis  = new double[] { 1.0,  0.90, 0.25, 0.0,  0.0,  0.0,  0.0,  0.0,  0.45, 0.95, 1.0 };

                double h = hour % 24.0;
                if (h < 0) h += 24.0;
                int seg = 0;
                for (int i = 0; i < ks.Length - 1; i++)
                    if (h >= ks[i] && h <= ks[i + 1]) { seg = i; break; }
                double t = (h - ks[seg]) / Math.Max(0.001, ks[seg + 1] - ks[seg]);
                skyTop = PetRenderer.Blend(tops[seg], tops[seg + 1], t);
                skyBot = PetRenderer.Blend(bots[seg], bots[seg + 1], t);
                beamC = PetRenderer.Blend(beams[seg], beams[seg + 1], t);
                beamAlphaFrac = bAlpha[seg] + (bAlpha[seg + 1] - bAlpha[seg]) * t;
                sunVis = sVis[seg] + (sVis[seg + 1] - sVis[seg]) * t;
                moonVis = mVis[seg] + (mVis[seg + 1] - mVis[seg]) * t;
                starVis = stVis[seg] + (stVis[seg + 1] - stVis[seg]) * t;
            }

            private void DrawWindowAndCurtains(DrawingContext dc, Rect r, ThemePalette th, PetState st, double s, double fullW, double fullH, double floorY)
            {
                DateTime now = DateTime.Now;
                double hourFloat = now.Hour + now.Minute / 60.0 + now.Second / 3600.0;
                bool rain = _o.IsRaining();
                bool snow = _o.IsSnowing();
                bool fog = _o.IsFoggy();
                bool overcast = _o.Settings.PetSyncWeather && _o._weather != null && _o._weather.HasData &&
                                (_o._weather.WeatherCode == 3 || _o._weather.WeatherCode == 2 || rain || snow || fog);

                Color rawTop, rawBot, rawBeam;
                double beamAlphaFrac, sunVis, moonVis, starVis;
                SampleSkyPalette(hourFloat, out rawTop, out rawBot, out rawBeam, out beamAlphaFrac, out sunVis, out moonVis, out starVis);

                // Gently soften sky for clouds/rain/fog while keeping real time-of-day unmistakably visible!
                if (overcast)
                {
                    Color mist = Color.FromRgb(102, 108, 118);
                    double dim = (rain || fog) ? 0.42 : 0.25;
                    rawTop = PetRenderer.Blend(rawTop, PetRenderer.Blend(rawTop, mist, 0.45), dim);
                    rawBot = PetRenderer.Blend(rawBot, PetRenderer.Blend(rawBot, mist, 0.45), dim);
                    sunVis *= (rain || fog) ? 0.25 : 0.55;
                    moonVis *= (rain || fog) ? 0.30 : 0.65;
                    starVis *= 0.20;
                    beamAlphaFrac *= 0.55;
                }

                bool day = sunVis > 0.35;
                Color skyTop = PetRenderer.NightSafe(th, rawTop);
                Color skyBot = PetRenderer.NightSafe(th, rawBot);

                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(th.Background, th.Border, 0.9)), new Pen(Solid(th.FlipCardEdge), Math.Max(1.5, 2.2 * s)), new Rect(r.X - 6 * s, r.Y - 6 * s, r.Width + 12 * s, r.Height + 12 * s), 8 * s, 8 * s);

                dc.PushClip(new RectangleGeometry(r, 4 * s, 4 * s));
                dc.DrawRectangle(new LinearGradientBrush(skyTop, skyBot, 90), null, r);

                // Subtle stars + fireflies smoothly fading in at dusk & out at dawn!
                if (starVis > 0.05)
                {
                    Color starC = PetRenderer.NightSafe(th, Color.FromRgb(214, 210, 198));
                    for (int i = 0; i < 16; i++)
                    {
                        double stx = r.X + ((i * 73) % 97) / 100.0 * r.Width;
                        double sty = r.Y + ((i * 41) % 66) / 100.0 * r.Height;
                        double tw = 0.35 + 0.65 * (Math.Sin(_o._animTime * 1.4 + i * 2.1) * 0.5 + 0.5);
                        dc.DrawEllipse(AlphaBrush(starC, (byte)(tw * starVis * 170)), null, new Point(stx, sty), 1.3 * s, 1.3 * s);
                    }
                    for (int f = 0; f < 3; f++)
                    {
                        double fx = r.X + (0.25 + f * 0.24 + Math.Sin(_o._animTime * 0.7 + f * 2.2) * 0.06) * r.Width;
                        double fy = r.Y + (0.76 + Math.Cos(_o._animTime * 0.9 + f) * 0.04) * r.Height;
                        byte fa = (byte)(starVis * (55 + 85 * (Math.Sin(_o._animTime * 2.2 + f * 1.8) * 0.5 + 0.5)));
                        dc.DrawEllipse(AlphaBrush(th.Accent, fa), null, new Point(fx, fy), 1.9 * s, 1.9 * s);
                    }
                }

                // Moving real-time Sun arc (06:00 left horizon -> 12:30 zenith -> 18:45 right horizon)!
                if (sunVis > 0.04)
                {
                    double sunProg = Math.Max(0.0, Math.Min(1.0, (hourFloat - 5.75) / 13.0));
                    double sx = r.X + r.Width * (0.14 + sunProg * 0.72);
                    double sy = r.Y + r.Height * (0.72 - Math.Sin(sunProg * Math.PI) * 0.50);
                    double sr = Math.Max(9, r.Height * 0.095);
                    double lowWarm = Math.Max(0.0, 1.0 - Math.Sin(sunProg * Math.PI) * 1.25);
                    Color sunRaw = PetRenderer.Blend(Color.FromRgb(236, 218, 174), Color.FromRgb(232, 154, 96), lowWarm);
                    Color sunC = PetRenderer.NightSafe(th, sunRaw);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(108 * sunVis), sunC.R, sunC.G, sunC.B), Color.FromArgb(0, sunC.R, sunC.G, sunC.B)), null, new Point(sx, sy), sr * 3.1, sr * 3.1);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(240 * sunVis), sunC.R, sunC.G, sunC.B), Color.FromArgb((byte)(185 * sunVis), sunC.R, sunC.G, sunC.B)), null, new Point(sx, sy), sr, sr);
                }

                // Moving real-time Moon arc (19:00 left -> 00:30 zenith -> 06:00 right)!
                if (moonVis > 0.04)
                {
                    double mH = (hourFloat >= 18.0) ? (hourFloat - 18.5) : (hourFloat + 5.5);
                    double mProg = Math.Max(0.0, Math.Min(1.0, mH / 11.5));
                    double mx = r.X + r.Width * (0.18 + mProg * 0.64);
                    double my = r.Y + r.Height * (0.62 - Math.Sin(mProg * Math.PI) * 0.42);
                    double mr = Math.Max(8, r.Height * 0.088);
                    Color moonC = PetRenderer.NightSafe(th, Color.FromRgb(210, 204, 190));
                    double skyT = Math.Max(0.0, Math.Min(1.0, (my - r.Y) / Math.Max(1.0, r.Height)));
                    Color moonMaskC = PetRenderer.Blend(skyTop, skyBot, skyT);
                    dc.PushOpacity(moonVis);
                    dc.DrawEllipse(AlphaBrush(moonC, 215), null, new Point(mx, my), mr, mr);
                    dc.DrawEllipse(Solid(moonMaskC), null, new Point(mx + mr * 0.42, my - mr * 0.18), mr * 0.9, mr * 0.9);
                    dc.Pop();
                }

                // Calm drifting clouds (more visible on daytime/overcast skies!)
                if (day || overcast)
                {
                    int cloudCount = overcast ? 3 : 1;
                    byte cloudA = (byte)(overcast ? (day ? 76 : 38) : 44);
                    Brush cb = AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(214, 210, 204)), cloudA);
                    for (int ci = 0; ci < cloudCount; ci++)
                    {
                        double drift = ((_o._animTime * (0.008 + ci * 0.003) + ci * 0.37) % 1.35) - 0.18;
                        double cxOff = r.X + drift * r.Width;
                        double cyBase = r.Y + r.Height * (0.34 + (ci % 2) * 0.14);
                        double cw = r.Width * (overcast ? 0.32 : 0.24), ch = r.Height * 0.06;
                        StreamGeometry cloud = new StreamGeometry();
                        using (StreamGeometryContext ctx = cloud.Open())
                        {
                            ctx.BeginFigure(new Point(cxOff - cw * 0.5, cyBase + ch * 0.45), true, true);
                            ctx.BezierTo(new Point(cxOff - cw * 0.55, cyBase - ch * 0.6), new Point(cxOff - cw * 0.25, cyBase - ch * 0.8), new Point(cxOff - cw * 0.14, cyBase - ch * 0.35), true, false);
                            ctx.BezierTo(new Point(cxOff - cw * 0.04, cyBase - ch * 1.45), new Point(cxOff + cw * 0.24, cyBase - ch * 1.35), new Point(cxOff + cw * 0.28, cyBase - ch * 0.25), true, false);
                            ctx.BezierTo(new Point(cxOff + cw * 0.48, cyBase - ch * 0.35), new Point(cxOff + cw * 0.56, cyBase + ch * 0.35), new Point(cxOff + cw * 0.44, cyBase + ch * 0.45), true, false);
                        }
                        cloud.Freeze();
                        dc.DrawGeometry(cb, null, cloud);
                    }
                }

                StreamGeometry hills = new StreamGeometry();
                using (StreamGeometryContext ctx = hills.Open())
                {
                    ctx.BeginFigure(new Point(r.X, r.Bottom), true, true);
                    ctx.LineTo(new Point(r.X, r.Y + r.Height * 0.78), true, false);
                    ctx.QuadraticBezierTo(new Point(r.X + r.Width * 0.30, r.Y + r.Height * 0.66), new Point(r.X + r.Width * 0.62, r.Y + r.Height * 0.79), true, false);
                    ctx.QuadraticBezierTo(new Point(r.X + r.Width * 0.82, r.Y + r.Height * 0.70), new Point(r.Right, r.Y + r.Height * 0.82), true, false);
                    ctx.LineTo(new Point(r.Right, r.Bottom), true, false);
                }
                hills.Freeze();
                dc.DrawGeometry(AlphaBrush(th.Background, day ? (byte)130 : (byte)188), null, hills);

                if (rain)
                {
                    Pen rp = new Pen(AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(176, 194, 210)), 115), Math.Max(1.0, 1.2 * s));
                    for (int i = 0; i < _o._drops.Count; i++)
                    {
                        WeatherDrop d = _o._drops[i];
                        dc.DrawLine(rp, new Point(r.X + d.X * r.Width, r.Y + d.Y * r.Height), new Point(r.X + d.X * r.Width - 4 * s, r.Y + d.Y * r.Height + d.Len * r.Height));
                    }
                    Brush beadB = AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(210, 222, 232)), 95);
                    for (int i = 0; i < _o._beads.Count; i++)
                    {
                        GlassBead b = _o._beads[i];
                        dc.DrawEllipse(beadB, null, new Point(r.X + b.X * r.Width, r.Y + b.Y * r.Height), b.Size * s, b.Size * 1.45 * s);
                    }
                }
                else if (snow)
                {
                    Brush sb = AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(215, 220, 226)), 150);
                    for (int i = 0; i < _o._drops.Count; i++)
                        dc.DrawEllipse(sb, null, new Point(r.X + _o._drops[i].X * r.Width, r.Y + _o._drops[i].Y * r.Height), 1.8 * s, 1.8 * s);
                }
                else if (fog)
                    dc.DrawRectangle(AlphaBrush(th.TextMuted, 48), null, r);

                Pen mp = new Pen(Solid(th.FlipCardEdge), Math.Max(2.2, 4.0 * s));
                dc.DrawLine(mp, new Point(r.X + r.Width / 2, r.Y), new Point(r.X + r.Width / 2, r.Bottom));
                dc.DrawLine(mp, new Point(r.X, r.Y + r.Height / 2), new Point(r.Right, r.Y + r.Height / 2));

                double openF = Math.Max(0.0, Math.Min(1.0, _o._curtainAnim));
                double curtW = r.Width * (0.505 - openF * 0.365);
                Color curtBase = PetRenderer.Blend(th.Surface, th.AccentDim, 0.85);
                Color curtFold = PetRenderer.Blend(curtBase, th.Background, 0.42);
                DrawCurtainSide(dc, r.X, r.Y, curtW, r.Height, curtBase, curtFold, true);
                DrawCurtainSide(dc, r.Right - curtW, r.Y, curtW, r.Height, curtBase, curtFold, false);
                dc.Pop();

                dc.DrawRoundedRectangle(Solid(th.TextMuted), null, new Rect(r.X - 18 * s, r.Y - 12 * s, r.Width + 36 * s, Math.Max(3.5, 5.5 * s)), 3 * s, 3 * s);
                dc.DrawEllipse(Solid(th.Accent), null, new Point(r.X - 20 * s, r.Y - 9.5 * s), 4.5 * s, 4.5 * s);
                dc.DrawEllipse(Solid(th.Accent), null, new Point(r.Right + 20 * s, r.Y - 9.5 * s), 4.5 * s, 4.5 * s);

                Rect sill = new Rect(r.X - 12 * s, r.Bottom + 1 * s, r.Width + 24 * s, Math.Max(6, 9 * s));
                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(th.Surface, th.FlipCardEdge, 0.85)), new Pen(Solid(th.Border), 1.0), sill, 3 * s, 3 * s);
                DrawSillPlant(dc, r.X + 26 * s, sill.Y, st.PlantGrowth, th, s);

                double cordX = r.Right + 16 * s;
                double cordTop = r.Y - 7 * s;
                double pullOffset = Math.Sin(_o._cordPullBounce * Math.PI * 2.5) * 14 * s * _o._cordPullBounce + (st.CurtainOpen ? 10 * s : 0);
                double cordBot = r.Bottom + 46 * s + pullOffset;
                _o._hitCord = new Rect(cordX - 18 * s, cordTop, 36 * s, cordBot - cordTop + 26 * s);

                dc.DrawLine(new Pen(Solid(th.Accent), Math.Max(1.4, 2.0 * s)), new Point(cordX, cordTop), new Point(cordX, cordBot));
                for (double by = cordTop + 14 * s; by < cordBot - 8 * s; by += 14 * s)
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(cordX, by), 2.1 * s, 2.1 * s);
                dc.DrawRoundedRectangle(Solid(th.Accent), new Pen(Solid(th.Background), 1.0), new Rect(cordX - 5 * s, cordBot - 2 * s, 10 * s, 14 * s), 5 * s, 5 * s);

                if (openF > 0.12)
                {
                    Color beamColor = PetRenderer.NightSafe(th, rawBeam);
                    byte maxA = (byte)(openF * beamAlphaFrac * 255.0);
                    StreamGeometry beam = new StreamGeometry();
                    using (StreamGeometryContext ctx = beam.Open())
                    {
                        ctx.BeginFigure(new Point(r.X + curtW * 0.65, r.Y + 4 * s), true, true);
                        ctx.LineTo(new Point(r.Right - curtW * 0.65, r.Y + 4 * s), true, false);
                        ctx.LineTo(new Point(r.Right + fullW * 0.12, floorY + fullH * 0.12), true, false);
                        ctx.LineTo(new Point(r.X + fullW * 0.01, floorY + fullH * 0.12), true, false);
                    }
                    beam.Freeze();
                    dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(maxA, beamColor.R, beamColor.G, beamColor.B), Color.FromArgb(0, beamColor.R, beamColor.G, beamColor.B), 90), null, beam);
                    if (day && openF > 0.35)
                    {
                        dc.PushClip(beam);
                        Brush mb = AlphaBrush(beamColor, (byte)(openF * 95));
                        for (int i = 0; i < _o._motes.Count; i++)
                        {
                            DustMote m = _o._motes[i];
                            dc.DrawEllipse(mb, null, new Point(r.X + m.X * (r.Width * 1.3), r.Y + m.Y * (floorY + fullH * 0.08 - r.Y)), m.Radius * s, m.Radius * s);
                        }
                        dc.Pop();
                    }
                }
            }

            private static void DrawCurtainSide(DrawingContext dc, double x, double y, double cw, double ch, Color baseC, Color foldC, bool isLeft)
            {
                dc.DrawRectangle(Solid(baseC), null, new Rect(x, y, cw, ch));
                int pleats = Math.Max(2, (int)(cw / 16));
                double pw = cw / pleats;
                for (int i = 0; i < pleats; i++)
                    if (i % 2 == 1) dc.DrawRectangle(AlphaBrush(foldC, 120), null, new Rect(x + i * pw, y, pw * 0.55, ch));
                dc.DrawRectangle(AlphaBrush(foldC, 180), null, new Rect(isLeft ? x + cw - 2 : x, y, 2, ch));
            }

            private void DrawSillPlant(DrawingContext dc, double cx, double sillY, double growth, ThemePalette th, double s)
            {
                _o._hitPlant = new Rect(cx - 18 * s, sillY - 46 * s, 36 * s, 48 * s);
                Color potC = PetRenderer.NightSafe(th, Color.FromRgb(148, 96, 72));
                StreamGeometry pot = new StreamGeometry();
                using (StreamGeometryContext ctx = pot.Open())
                {
                    ctx.BeginFigure(new Point(cx - 10 * s, sillY - 14 * s), true, true);
                    ctx.LineTo(new Point(cx + 10 * s, sillY - 14 * s), true, false);
                    ctx.LineTo(new Point(cx + 7 * s, sillY), true, false);
                    ctx.LineTo(new Point(cx - 7 * s, sillY), true, false);
                }
                pot.Freeze();
                dc.DrawGeometry(Solid(potC), null, pot);
                dc.DrawRoundedRectangle(Solid(PetRenderer.Blend(potC, th.TextPrimary, 0.14)), null, new Rect(cx - 11.5 * s, sillY - 17 * s, 23 * s, 4 * s), 2 * s, 2 * s);

                Color stemC = PetRenderer.NightSafe(th, Color.FromRgb(86, 118, 92));
                Color leafC = PetRenderer.NightSafe(th, Color.FromRgb(106, 148, 116));
                double sway = Math.Sin(_o._animTime * 1.1) * 1.8 * s;
                double stemTop = sillY - 24 * s - growth * 0.16 * s;
                dc.DrawLine(new Pen(Solid(stemC), Math.Max(1.2, 1.8 * s)), new Point(cx, sillY - 17 * s), new Point(cx + sway * 0.6, stemTop));
                int leaves = 2 + (int)(growth / 22.0);
                for (int i = 0; i < leaves; i++)
                {
                    double side = (i % 2 == 0 ? -1 : 1);
                    double ly = sillY - 20 * s - i * 4.2 * s;
                    double reach = (6 + (i % 3) * 3) * s;
                    dc.DrawEllipse(AlphaBrush(leafC, 215), null, new Point(cx + side * reach + sway, ly), 6.2 * s, 3.0 * s);
                }
                if (growth >= 85)
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(cx + sway * 0.7, stemTop - 2 * s), 3.6 * s, 3.6 * s);
            }

            private void DrawFloorLamp(DrawingContext dc, double x, double baseY, ThemePalette th, bool on, double s)
            {
                _o._hitLamp = new Rect(x - 32 * s, baseY - 175 * s, 64 * s, 180 * s);
                if (on)
                {
                    double breathe = 1.0 + Math.Sin(_o._animTime * 1.3) * 0.04;
                    Color glow = PetRenderer.NightSafe(th, Color.FromRgb(228, 178, 108));
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(64, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B)), null, new Point(x - 10 * s, baseY - 115 * s), 125 * s * breathe, 125 * s * breathe);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(28, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B)), null, new Point(x - 18 * s, baseY), 55 * s, 14 * s);
                }
                Pen pole = new Pen(Solid(th.TextMuted), Math.Max(2.0, 3.0 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawEllipse(Solid(th.FlipCardEdge), new Pen(Solid(th.Border), 1.0), new Point(x, baseY), 19 * s, 5.2 * s);
                dc.DrawLine(pole, new Point(x, baseY - 2 * s), new Point(x, baseY - 124 * s));
                StreamGeometry arm = new StreamGeometry();
                using (StreamGeometryContext ctx = arm.Open())
                {
                    ctx.BeginFigure(new Point(x, baseY - 124 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(x, baseY - 150 * s), new Point(x - 18 * s, baseY - 135 * s), true, false);
                }
                arm.Freeze();
                dc.DrawGeometry(null, pole, arm);
                dc.DrawEllipse(Solid(th.Accent), null, new Point(x - 18 * s, baseY - 135.5 * s), 2.8 * s, 2.8 * s);
                StreamGeometry shade = new StreamGeometry();
                using (StreamGeometryContext ctx = shade.Open())
                {
                    ctx.BeginFigure(new Point(x - 28 * s, baseY - 135 * s), true, true);
                    ctx.LineTo(new Point(x - 8 * s, baseY - 135 * s), true, false);
                    ctx.LineTo(new Point(x + 2 * s, baseY - 112 * s), true, false);
                    ctx.LineTo(new Point(x - 38 * s, baseY - 112 * s), true, false);
                }
                shade.Freeze();
                dc.DrawGeometry(Solid(on ? PetRenderer.Blend(th.Accent, th.Surface, 0.25) : th.FlipCard), new Pen(Solid(th.Border), 1.2), shade);
                if (on)
                    dc.DrawEllipse(Solid(PetRenderer.NightSafe(th, Color.FromRgb(236, 206, 152))), null, new Point(x - 18 * s, baseY - 112 * s), 7 * s, 3 * s);
            }

            private void DrawBowls(DrawingContext dc, double w, double y, PetSpecies sp, PetState st, ThemePalette th, double s)
            {
                // Shared cozy ceramic food & water bowls on the room floor (including relocated Bird seed & water dishes!)
                double fx = w * 0.60;
                double wx = w * 0.67;
                dc.DrawRoundedRectangle(AlphaBrush(th.FlipCardEdge, 150), null, new Rect(fx - 25 * s, y - 4 * s, (wx - fx) + 50 * s, 20 * s), 6 * s, 6 * s);
                _o._hitFoodBowl = new Rect(fx - 22 * s, y - 24 * s, 44 * s, 36 * s);
                _o._hitWaterBowl = new Rect(wx - 22 * s, y - 24 * s, 44 * s, 36 * s);

                // Ceramic Food bowl
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), 1.2), new Rect(fx - 16 * s, y - 5 * s, 32 * s, 14 * s), 5 * s, 5 * s);
                dc.DrawEllipse(Solid(th.Background), null, new Point(fx, y - 5 * s), 12.2 * s, 4.0 * s);
                if (st.FoodBowlLevel > 3)
                {
                    double frac = Math.Max(0.15, Math.Min(1.0, st.FoodBowlLevel / 100.0));
                    Color foodC = PetRenderer.NightSafe(th,
                        sp == PetSpecies.Bird ? Color.FromRgb(192, 162, 98) :
                        (sp == PetSpecies.Rabbit ? Color.FromRgb(196, 120, 74) :
                        (sp == PetSpecies.GuineaPig ? Color.FromRgb(112, 150, 108) : Color.FromRgb(166, 122, 82))));
                    dc.DrawEllipse(Solid(foodC), null, new Point(fx, y - (4.5 + frac * 2.5) * s), 11.8 * s * (0.45 + frac * 0.55), (2.2 + frac * 4.0) * s);
                }
                // Ceramic Water bowl
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), 1.2), new Rect(wx - 16 * s, y - 5 * s, 32 * s, 14 * s), 5 * s, 5 * s);
                dc.DrawEllipse(Solid(th.Background), null, new Point(wx, y - 5 * s), 12.2 * s, 4.0 * s);
                if (st.WaterBowlLevel > 3)
                {
                    double frac = Math.Max(0.18, Math.Min(1.0, st.WaterBowlLevel / 100.0));
                    Color waterC = PetRenderer.NightSafe(th, Color.FromRgb(108, 142, 166));
                    dc.DrawEllipse(AlphaBrush(waterC, (byte)(120 + frac * 80)), null, new Point(wx, y - 5 * s), 11.8 * s * (0.45 + frac * 0.55), 3.9 * s * (0.55 + frac * 0.45));
                    if (frac > 0.35) dc.DrawEllipse(AlphaBrush(th.TextPrimary, 65), null, new Point(wx - 3 * s, y - 5.5 * s), 3.8 * s, 1.0 * s);
                }
            }

            private void DrawSpeciesFurniture(DrawingContext dc, PetSpecies sp, double w, double floorY, ThemePalette th, double s)
            {
                double cx = w * 0.16;
                double groundY = floorY + (ActualHeight - floorY) * 0.25;
                _o._hitPom = Rect.Empty;

                if (sp == PetSpecies.Cat)
                {
                    Color postC = PetRenderer.Blend(th.Surface, th.AccentDim, 0.72);
                    Color plushC = PetRenderer.Blend(th.FlipCard, th.TextMuted, 0.14);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 56 * s, groundY - 8 * s, 112 * s, 14 * s), 5 * s, 5 * s);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 44 * s, groundY - 58 * s, 58 * s, 50 * s), 7 * s, 7 * s);
                    dc.DrawEllipse(Solid(th.Background), null, new Point(cx - 15 * s, groundY - 30 * s), 15 * s, 18 * s);
                    dc.DrawRoundedRectangle(Solid(postC), new Pen(Solid(th.Border), 1.0), new Rect(cx + 21 * s, groundY - 80 * s, 14 * s, 72 * s), 4 * s, 4 * s);
                    for (int wy = 1; wy <= 5; wy++)
                        dc.DrawLine(new Pen(AlphaBrush(th.Border, 120), 1.0), new Point(cx + 22 * s, groundY - 12 * wy * s), new Point(cx + 34 * s, groundY - 12 * wy * s));
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 15 * s, groundY - 88 * s, 66 * s, 10 * s), 4 * s, 4 * s);
                    dc.DrawRoundedRectangle(Solid(postC), new Pen(Solid(th.Border), 1.0), new Rect(cx - 8 * s, groundY - 134 * s, 14 * s, 48 * s), 4 * s, 4 * s);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Accent), 1.0), new Rect(cx - 42 * s, groundY - 146 * s, 84 * s, 18 * s), 9 * s, 9 * s);
                    double sway = Math.Sin(_o._pomSwingPos) * 14 * s;
                    double pomX = cx + 31 * s + sway;
                    double pomY = groundY - 52 * s - Math.Abs(sway) * 0.16;
                    _o._hitPom = new Rect(pomX - 14 * s, pomY - 14 * s, 28 * s, 28 * s);
                    dc.DrawLine(new Pen(Solid(th.TextMuted), 1.0), new Point(cx + 31 * s, groundY - 78 * s), new Point(pomX, pomY));
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(pomX, pomY), 5.2 * s, 5.2 * s);
                }
                else if (sp == PetSpecies.Dog)
                {
                    Color bedBase = PetRenderer.Blend(th.SurfaceHover, th.AccentDim, 0.72);
                    double indent = (!_o.IsPetOutside && Math.Abs(_o._petX - 0.165) < 0.08) ? _o._cushionIndent * 3.0 * s : 0;
                    dc.DrawEllipse(AlphaBrush(Colors.Black, 50), null, new Point(cx, groundY + 4 * s), 64 * s, 10 * s);
                    dc.DrawRoundedRectangle(Solid(bedBase), new Pen(Solid(th.Border), 1.5), new Rect(cx - 60 * s, groundY - 22 * s + indent * 0.6, 120 * s, 32 * s - indent * 0.4), 16 * s, 16 * s);
                    dc.DrawEllipse(Solid(th.FlipCard), new Pen(AlphaBrush(th.Accent, 78), 1.1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, new Point(cx, groundY - 12 * s + indent), 45 * s, 9.5 * s);
                    double bx = cx + 52 * s, by = groundY - 2 * s;
                    Brush boneB = Solid(PetRenderer.NightSafe(th, Color.FromRgb(206, 198, 182)));
                    dc.DrawRoundedRectangle(boneB, null, new Rect(bx - 10 * s, by - 3 * s, 20 * s, 6 * s), 2 * s, 2 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx - 10 * s, by - 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx - 10 * s, by + 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx + 10 * s, by - 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx + 10 * s, by + 2.5 * s), 3.4 * s, 3.4 * s);
                }
                else if (sp == PetSpecies.Bird)
                {
                    // Soft Storybook 2D open wooden Bird Stand (no cage!) with turned post, wide perch bar & hanging swing!
                    double bcx, bGroundY, standBarY, swingY, barHalfW;
                    GetBirdStandMetrics(w, ActualHeight, floorY, s, out bcx, out bGroundY, out standBarY, out swingY, out barHalfW);
                    Color woodDark = PetRenderer.NightSafe(th, Color.FromRgb(112, 82, 58));
                    Color woodMid = PetRenderer.NightSafe(th, Color.FromRgb(146, 110, 76));
                    Color ropeC = PetRenderer.Blend(th.TextMuted, th.Accent, 0.35);

                    // Soft drop shadow + weighted round wooden base flush on groundY
                    dc.DrawEllipse(AlphaBrush(Colors.Black, 56), null, new Point(bcx, bGroundY + 3 * s), 48 * s, 8.5 * s);
                    dc.DrawEllipse(new LinearGradientBrush(woodMid, woodDark, 90), new Pen(Solid(th.Border), 1.3), new Point(bcx, bGroundY - 2 * s), 44 * s, 10.5 * s);
                    dc.DrawEllipse(Solid(PetRenderer.Blend(woodMid, th.TextPrimary, 0.14)), null, new Point(bcx, bGroundY - 4 * s), 34 * s, 5.5 * s);

                    // Turned vertical wooden trunk + brass collar rings
                    dc.DrawRoundedRectangle(new LinearGradientBrush(woodDark, woodMid, 0), new Pen(Solid(th.Border), 1.1), new Rect(bcx - 5.5 * s, standBarY + 2 * s, 11 * s, Math.Max(12, bGroundY - standBarY - 6 * s)), 3 * s, 3 * s);
                    dc.DrawRoundedRectangle(Solid(th.Accent), null, new Rect(bcx - 7.5 * s, standBarY + 8 * s, 15 * s, 3.8 * s), 1.8 * s, 1.8 * s);
                    dc.DrawRoundedRectangle(Solid(th.Accent), null, new Rect(bcx - 8 * s, bGroundY - 12 * s, 16 * s, 4 * s), 2 * s, 2 * s);

                    // Side curved wooden upright & overhead arm holding the swinging perch
                    double armLeft = bcx - barHalfW + 10 * s;
                    double armTopY = swingY - 28 * s;
                    Pen armPen = new Pen(Solid(woodDark), Math.Max(2.8, 4.4 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(armPen, new Point(armLeft, standBarY + 2 * s), new Point(armLeft, armTopY + 12 * s));
                    StreamGeometry armCurve = new StreamGeometry();
                    using (StreamGeometryContext ctx = armCurve.Open())
                    {
                        ctx.BeginFigure(new Point(armLeft, armTopY + 12 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(armLeft, armTopY - 6 * s), new Point(bcx, armTopY), true, false);
                    }
                    armCurve.Freeze();
                    dc.DrawGeometry(null, armPen, armCurve);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx, armTopY), 3.4 * s, 3.4 * s);

                    // Hanging rope & smooth wooden swing bar centered right at bcx!
                    double swAngle = Math.Sin(_o._birdSwingPos) * 14 * s;
                    Pen ropePen = new Pen(AlphaBrush(ropeC, 210), Math.Max(1.2, 1.6 * s));
                    dc.DrawLine(ropePen, new Point(bcx - 16 * s, armTopY + 1 * s), new Point(bcx - 18 * s + swAngle, swingY + 1.5 * s));
                    dc.DrawLine(ropePen, new Point(bcx + 16 * s, armTopY + 1 * s), new Point(bcx + 18 * s + swAngle, swingY + 1.5 * s));
                    dc.DrawRoundedRectangle(Solid(woodMid), new Pen(Solid(th.Border), 1.0), new Rect(bcx - 24 * s + swAngle, swingY, 48 * s, 6.2 * s), 3.1 * s, 3.1 * s);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx - 24 * s + swAngle, swingY + 3.1 * s), 2.8 * s, 2.8 * s);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx + 24 * s + swAngle, swingY + 3.1 * s), 2.8 * s, 2.8 * s);

                    // Main wide horizontal wooden perch bar with carved brass end-caps
                    dc.DrawRoundedRectangle(new LinearGradientBrush(PetRenderer.Blend(woodMid, th.TextPrimary, 0.14), woodDark, 90), new Pen(Solid(th.Border), 1.2), new Rect(bcx - barHalfW, standBarY, barHalfW * 2, 8.5 * s), 4.2 * s, 4.2 * s);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx - barHalfW, standBarY + 4.2 * s), 4.2 * s, 4.2 * s);
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx + barHalfW, standBarY + 4.2 * s), 4.2 * s, 4.2 * s);
                }
                else if (sp == PetSpecies.GuineaPig)
                {
                    Color hutC = PetRenderer.NightSafe(th, Color.FromRgb(126, 98, 72));
                    dc.DrawRoundedRectangle(Solid(hutC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 48 * s, groundY - 46 * s, 82 * s, 50 * s), 22 * s, 22 * s);
                    dc.DrawRoundedRectangle(Solid(th.Background), null, new Rect(cx - 22 * s, groundY - 26 * s, 30 * s, 30 * s), 15 * s, 15 * s);
                    Pen hay = new Pen(AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(186, 156, 92)), 195), 2.0);
                    for (int i = 0; i < 6; i++)
                        dc.DrawLine(hay, new Point(cx + 38 * s + i * 3.5 * s, groundY + 2 * s), new Point(cx + 32 * s + i * 5 * s, groundY - 12 * s - (i % 2) * 5 * s));
                }
                else // Rabbit
                {
                    Color nestC = PetRenderer.Blend(th.SurfaceHover, th.AccentDim, 0.8);
                    dc.DrawEllipse(Solid(nestC), new Pen(Solid(th.Border), 1.4), new Point(cx, groundY - 4 * s), 52 * s, 15 * s);
                    dc.DrawEllipse(Solid(th.FlipCard), null, new Point(cx, groundY - 6 * s), 38 * s, 9.5 * s);
                    dc.DrawRoundedRectangle(Solid(PetRenderer.NightSafe(th, Color.FromRgb(192, 114, 68))), null, new Rect(cx + 42 * s, groundY - 5 * s, 18 * s, 6 * s), 3 * s, 3 * s);
                }
            }

            private void DrawToy(DrawingContext dc, double tx, double ty, PetSpecies sp, ThemePalette th, double s, double r)
            {
                _o._hitToy = new Rect(tx - r - 10 * s, ty - r - 10 * s, (r + 10 * s) * 2, (r + 10 * s) * 2);
                double sq = _o._toySquash * 0.22;
                dc.PushTransform(new TranslateTransform(tx, ty));
                dc.PushTransform(new ScaleTransform(1.0 + sq, 1.0 - sq));
                dc.PushTransform(new RotateTransform(_o._toySpin * 57.2957795));

                EllipseGeometry ballGeo = new EllipseGeometry(new Point(0, 0), r, r);
                ballGeo.Freeze();

                if (sp == PetSpecies.Dog)
                {
                    // Classic fuzzy tennis ball with curved stitched seam & 3D directional shading
                    Color baseC = PetRenderer.NightSafe(th, Color.FromRgb(178, 162, 92));
                    Color hiC = PetRenderer.Blend(baseC, th.TextPrimary, 0.34);
                    Color loC = PetRenderer.Blend(baseC, th.Background, 0.42);
                    RadialGradientBrush rg = new RadialGradientBrush(hiC, loC) { GradientOrigin = new Point(0.32, 0.28), Center = new Point(0.38, 0.34), RadiusX = 0.72, RadiusY = 0.72 };
                    dc.DrawGeometry(rg, new Pen(Solid(PetRenderer.Blend(baseC, th.Background, 0.55)), 1.15), ballGeo);
                    dc.PushClip(ballGeo);
                    Pen seamP = new Pen(AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(236, 232, 220)), 185), Math.Max(1.3, 1.8 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawEllipse(null, seamP, new Point(-r * 0.88, 0), r * 0.72, r * 0.96);
                    dc.DrawEllipse(null, seamP, new Point(r * 0.88, 0), r * 0.72, r * 0.96);
                    dc.Pop();
                }
                else if (sp == PetSpecies.Cat)
                {
                    // Cozy wound yarn ball with layered curved strands
                    Color baseC = PetRenderer.NightSafe(th, th.Accent);
                    Color hiC = PetRenderer.Blend(baseC, th.TextPrimary, 0.32);
                    Color loC = PetRenderer.Blend(baseC, th.Background, 0.42);
                    RadialGradientBrush rg = new RadialGradientBrush(hiC, loC) { GradientOrigin = new Point(0.32, 0.28), Center = new Point(0.38, 0.34), RadiusX = 0.72, RadiusY = 0.72 };
                    dc.DrawGeometry(rg, new Pen(Solid(PetRenderer.Blend(baseC, th.Background, 0.52)), 1.15), ballGeo);
                    dc.PushClip(ballGeo);
                    Pen y1 = new Pen(AlphaBrush(th.Background, 145), Math.Max(1.1, 1.4 * s));
                    Pen y2 = new Pen(AlphaBrush(hiC, 155), Math.Max(0.9, 1.1 * s));
                    dc.DrawEllipse(null, y1, new Point(0, -r * 0.15), r * 0.95, r * 0.42);
                    dc.DrawEllipse(null, y1, new Point(-r * 0.12, r * 0.18), r * 0.88, r * 0.48);
                    dc.DrawLine(y2, new Point(-r * 0.65, -r * 0.75), new Point(r * 0.72, r * 0.58));
                    dc.DrawLine(y1, new Point(-r * 0.78, r * 0.45), new Point(r * 0.55, -r * 0.72));
                    dc.Pop();
                }
                else
                {
                    // Soft two-tone stitched plush/rubber play ball
                    Color baseC = PetRenderer.NightSafe(th, th.Accent);
                    Color altC = PetRenderer.Blend(baseC, th.TextPrimary, 0.36);
                    Color loC = PetRenderer.Blend(baseC, th.Background, 0.42);
                    RadialGradientBrush rg = new RadialGradientBrush(altC, loC) { GradientOrigin = new Point(0.32, 0.28), Center = new Point(0.38, 0.34), RadiusX = 0.72, RadiusY = 0.72 };
                    dc.DrawGeometry(rg, new Pen(Solid(PetRenderer.Blend(baseC, th.Background, 0.5)), 1.15), ballGeo);
                    dc.PushClip(ballGeo);
                    dc.DrawEllipse(AlphaBrush(th.Surface, 120), null, new Point(0, 0), r * 0.44, r * 1.05);
                    dc.DrawLine(new Pen(AlphaBrush(th.Background, 125), 1.1 * s), new Point(-r, 0), new Point(r, 0));
                    dc.Pop();
                }

                // Subtle soft matte specular highlight
                dc.DrawEllipse(AlphaBrush(th.TextPrimary, 72), null, new Point(-r * 0.32, -r * 0.34), r * 0.24, r * 0.16);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }

            private void DrawMoodBubble(DrawingContext dc, double x, double y, ThemePalette th, PetState st, double s)
            {
                string need = "";
                if (st.Hunger < 35) need = "food";
                else if (st.Thirst < 35) need = "water";
                else if (st.Sunlight < 35 && !st.CurtainOpen) need = "sun";
                else if (st.Happiness < 35) need = "play";
                if (need.Length == 0) return;
                double bob = Math.Sin(_o._animTime * 2.5) * 3 * s;
                Rect br = new Rect(x - 13 * s, y - 24 * s + bob, 26 * s, 20 * s);
                dc.DrawRoundedRectangle(AlphaBrush(th.Background, 200), new Pen(AlphaBrush(th.Accent, 140), 1.0), br, 9 * s, 9 * s);
                Point center = new Point(br.X + br.Width / 2, br.Y + br.Height / 2);
                if (need == "sun") dc.DrawEllipse(Solid(th.Accent), null, center, 4.5 * s, 4.5 * s);
                else if (need == "water") dc.DrawEllipse(Solid(PetRenderer.NightSafe(th, Color.FromRgb(118, 154, 178))), null, center, 3.8 * s, 4.5 * s);
                else if (need == "food") dc.DrawRoundedRectangle(Solid(th.Accent), null, new Rect(center.X - 5 * s, center.Y - 2 * s, 10 * s, 5 * s), 2 * s, 2 * s);
                else dc.DrawEllipse(null, new Pen(Solid(th.Accent), 1.8 * s), center, 4.5 * s, 4.5 * s);
            }

            private void DrawParticles(DrawingContext dc, double w, double h, ThemePalette th, double s)
            {
                for (int i = 0; i < _o._particles.Count; i++)
                {
                    Particle pt = _o._particles[i];
                    double fade = 1.0 - (pt.Life / pt.MaxLife);
                    byte a = (byte)Math.Max(0, Math.Min(230, fade * 220));
                    double px = pt.X * w, py = pt.Y * h;
                    if (pt.Kind == "heart")
                    {
                        Brush hb = AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(206, 128, 122)), a);
                        double r = 3.6 * pt.Size * s;
                        dc.DrawEllipse(hb, null, new Point(px - r * 0.7, py), r, r);
                        dc.DrawEllipse(hb, null, new Point(px + r * 0.7, py), r, r);
                        StreamGeometry tri = new StreamGeometry();
                        using (StreamGeometryContext ctx = tri.Open())
                        {
                            ctx.BeginFigure(new Point(px - r * 1.5, py + r * 0.4), true, true);
                            ctx.LineTo(new Point(px + r * 1.5, py + r * 0.4), true, false);
                            ctx.LineTo(new Point(px, py + r * 2.2), true, false);
                        }
                        tri.Freeze();
                        dc.DrawGeometry(hb, null, tri);
                    }
                    else if (pt.Kind == "z")
                    {
                        Pen zp = new Pen(AlphaBrush(th.TextMuted, a), Math.Max(1.2, 1.5 * s));
                        double sz = 4.2 * pt.Size * s;
                        dc.DrawLine(zp, new Point(px - sz, py - sz), new Point(px + sz, py - sz));
                        dc.DrawLine(zp, new Point(px + sz, py - sz), new Point(px - sz, py + sz));
                        dc.DrawLine(zp, new Point(px - sz, py + sz), new Point(px + sz, py + sz));
                    }
                    else if (pt.Kind == "note")
                    {
                        Brush nb = AlphaBrush(th.Accent, a);
                        Pen np = new Pen(nb, Math.Max(1.2, 1.6 * s));
                        dc.DrawEllipse(nb, null, new Point(px, py), 3.0 * s, 2.3 * s);
                        dc.DrawLine(np, new Point(px + 2.5 * s, py), new Point(px + 2.5 * s, py - 10 * s));
                        dc.DrawLine(np, new Point(px + 2.5 * s, py - 10 * s), new Point(px + 7.5 * s, py - 7.5 * s));
                    }
                    else if (pt.Kind == "ripple")
                    {
                        double rr = (1.0 - fade) * 14 * s + 3 * s;
                        dc.DrawEllipse(null, new Pen(AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(128, 166, 192)), a), 1.2 * s), new Point(px, py), rr, rr * 0.35);
                    }
                    else if (pt.Kind == "drop" || pt.Kind == "mist")
                        dc.DrawEllipse(AlphaBrush(PetRenderer.NightSafe(th, Color.FromRgb(128, 166, 192)), a), null, new Point(px, py), 2.1 * pt.Size * s, 2.8 * pt.Size * s);
                    else if (pt.Kind == "dust")
                        dc.DrawEllipse(AlphaBrush(th.TextMuted, (byte)(a * 0.65)), null, new Point(px, py), 3.2 * pt.Size * s, 2.2 * pt.Size * s);
                    else
                        dc.DrawEllipse(AlphaBrush(th.Accent, a), null, new Point(px, py), 2.5 * pt.Size * s, 2.5 * pt.Size * s);
                }
            }
        }
    }
}
