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
            MusicVibing
        }

        private sealed class Particle
        {
            public double X, Y, Vx, Vy, Life, MaxLife, Size;
            public string Kind; // "heart", "z", "note", "crumb", "ripple", "spark", "drop", "dust", "q", "mist"
        }

        private sealed class WeatherDrop
        {
            public double X, Y, Speed, Len;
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

        // Simulation state (normalized room coordinates: 0..1)
        private PetActivity _activity = PetActivity.Idle;
        private PetSpecies _lastSpecies = (PetSpecies)(-1);
        private double _petX = 0.44;
        private double _targetX = 0.44;
        private double _petAnchorYNorm = 0.78;
        private int _catPerchTier; // -1 = floor, 0 = lower cubby, 1 = mid shelf, 2 = top perch
        private int _targetCatTier = -1;
        private bool _birdOnSwing;
        private bool _facingRight = true;
        private double _animTime;
        private double _activityTimer = 3.2;
        private double _blinkTimer = 3.0;
        private bool _isBlinking;
        private double _earTwitchTimer = 4.2;
        private double _earTwitch;
        private double _happyWiggle;
        private double _curtainAnim = 1.0;
        private double _cordPullBounce;
        private double _pomSwingVel;
        private double _pomSwingPos;
        private double _birdSwingPos;
        private double _birdSwingVel;
        private double _landingSquash;
        private double _zoomieBurst;
        private double _eatSipTick;
        private double _popcornY;
        private double _popcornVy;
        private double _headTilt;
        private double _lastCursorNormX = 0.5;
        private double _lastCursorNormY = 0.5;

        // Gravity / vertical offset (in DIPs, negative = lifted above surface)
        private double _petYOffset;
        private double _petVy;
        private bool _petInAir;

        // Drag & drop state
        private bool _pointerDownOnPet;
        private bool _isDraggingPet;
        private bool _isDraggingToy;
        private bool _isDraggingCord;
        private Point _pointerDownPos;
        private Point _lastDragPos;
        private double _dragVelX;
        private double _dragVelY;

        // Persistent resting toy in the room
        private bool _toyVisible = true;
        private double _toyX = 0.51;
        private double _toyY = 0.78; // normalized Y (adjusted to floor on render)
        private double _toyVx;
        private double _toyVy;
        private double _toySpin;
        private bool _toyBouncing;

        // Audio / music reactivity
        private bool _musicIsPlaying;
        private float _audioLevel;
        private float _audioBass;
        private float _smoothBass;
        private double _musicEnergy;
        private double _beatPulse;
        private float _prevBass;

        // External environment
        private WeatherData _weather = new WeatherData();
        private double _lastSaveTick;
        private double _lastDecayTick;
        private bool _isHovered;

        // Interactive hit rectangles (updated each render, in DIPs)
        private Rect _hitWindow;
        private Rect _hitCord;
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
        private readonly List<DustMote> _motes = new List<DustMote>();
        private readonly Random _rng = new Random();

        public override WidgetKind Kind { get { return WidgetKind.Pet; } }
        public override string DisplayTitle { get { return "Pet Room"; } }

        public PetWidget(AudioVisualizerService audio, Action saveSettingsCallback)
        {
            _audio = audio;
            _saveSettingsCallback = saveSettingsCallback;

            for (int i = 0; i < 28; i++)
            {
                _drops.Add(new WeatherDrop
                {
                    X = _rng.NextDouble(),
                    Y = _rng.NextDouble(),
                    Speed = 0.45 + _rng.NextDouble() * 0.45,
                    Len = 0.03 + _rng.NextDouble() * 0.035
                });
            }
            for (int i = 0; i < 18; i++)
            {
                _motes.Add(new DustMote
                {
                    X = _rng.NextDouble(),
                    Y = _rng.NextDouble(),
                    Phase = _rng.NextDouble() * Math.PI * 2.0,
                    Radius = 1.0 + _rng.NextDouble() * 1.5,
                    Speed = 0.015 + _rng.NextDouble() * 0.02
                });
            }

            _scene = new PetSceneCanvas(this);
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

            // Bottom floating care dock (whisper-quiet, fades in on hover or always visible)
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
            _careButtonsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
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

        protected override void ApplyThemeAndSettings()
        {
            ApplyOfflineDecay();
            PetSpecies sp = State.GetSpecies();
            if (_lastSpecies != sp)
            {
                _lastSpecies = sp;
                double homeX = (sp == PetSpecies.Bird) ? 0.175 : 0.44;
                _petX = homeX;
                _targetX = homeX;
                _catPerchTier = -1;
                _targetCatTier = -1;
                _birdOnSwing = false;
                _petYOffset = 0;
                _petVy = 0;
                _petInAir = false;
                _activity = PetActivity.Idle;
                _activityTimer = 3.0 + _rng.NextDouble() * 2.0;
                _toyX = (sp == PetSpecies.Bird) ? 0.175 : 0.51;
                _toyY = 0.78;
                _toyBouncing = false;
                _toyVisible = (sp != PetSpecies.Bird);
            }
            _curtainAnim = State.CurtainOpen ? 1.0 : 0.0;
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
            AddCareButton(_activity == PetActivity.Sleeping ? "Wake" : "Sleep", TriggerToggleSleep);
            AddCareButton(State.CurtainOpen ? "Close" : "Sunlight", TriggerToggleCurtain);
            AddCareButton(State.LampOn ? "Lamp Off" : "Lamp", TriggerToggleLamp);
        }

        private void AddCareButton(string label, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 5, 12, 5),
                Margin = new Thickness(2, 0, 2, 0),
                UseLayoutRounding = true,
                Cursor = Cursors.Hand,
                Tag = "interactive",
                Background = Brushes.Transparent
            };
            TextBlock tb = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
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
            _petNameLabel.Foreground = Theme.TextPrimaryBrush;
            _petNameLabel.Text = nm + "  ·  " + PetState.FormatSpeciesName(st.GetSpecies()).ToUpperInvariant() + "  ·  DAY " + st.GetDaysTogether();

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

        // ---- Care Actions (refill bowls / toss toys — NEVER force the pet!) ----
        private void TriggerFillFood()
        {
            PetState st = State;
            bool isBird = (st.GetSpecies() == PetSpecies.Bird);
            st.FoodBowlLevel = 100;
            st.TotalFeeds++;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            // Visual scoop pour above the dish only — pet chooses when to walk over & eat!
            double bx = isBird ? 0.195 : 0.625;
            double by = isBird ? Math.Max(0.24, _petAnchorYNorm - 0.02) : 0.72;
            SpawnBurst("crumb", bx, by, 7);
            SaveAndRefreshHud();
        }

        private void TriggerFillWater()
        {
            PetState st = State;
            bool isBird = (st.GetSpecies() == PetSpecies.Bird);
            st.WaterBowlLevel = 100;
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            // Visual water splash/ripple in the dish only — pet chooses when to drink!
            double bx = isBird ? 0.155 : 0.705;
            double by = isBird ? Math.Max(0.24, _petAnchorYNorm - 0.02) : 0.73;
            SpawnBurst("drop", bx, by - 0.03, 5);
            SpawnBurst("ripple", bx, by + 0.01, 2);
            SaveAndRefreshHud();
        }

        private void TriggerWaterPlant()
        {
            PetState st = State;
            st.PlantGrowth = Math.Min(100, st.PlantGrowth + 8);
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
            double px = (_hitWindow.Width > 10 && _scene.ActualWidth > 10)
                ? (_hitWindow.X + 26) / _scene.ActualWidth
                : 0.30;
            double py = (_hitWindow.Height > 10 && _scene.ActualHeight > 10)
                ? (_hitWindow.Bottom - 16) / _scene.ActualHeight
                : 0.48;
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
                SpawnBurst("spark", 0.175, Math.Max(0.18, _petAnchorYNorm - 0.04), 4);
                SaveAndRefreshHud();
                return;
            }
            _toyVisible = true;
            _toyBouncing = true;
            _toyX = 0.34 + _rng.NextDouble() * 0.28;
            _toyY = 0.62;
            _toyVx = (_rng.NextDouble() < 0.5 ? -1 : 1) * (0.18 + _rng.NextDouble() * 0.14);
            _toyVy = -0.34;
            SpawnBurst("spark", _toyX, _toyY, 4);
            // Pet does NOT get forced to chase — it notices and chooses based on mood/energy later
            if (_activity != PetActivity.Sleeping && st.Energy > 42 && _rng.NextDouble() < 0.38)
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
            _earTwitch = 1.0;
            SpawnBurst("heart", _petX, Math.Max(0.12, _petAnchorYNorm - 0.09), 3);
            if (st.GetSpecies() == PetSpecies.GuineaPig && _popcornY == 0)
                _popcornVy = -1.9; // Cute happy guinea-pig popcorn hop!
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

        private void TriggerToggleLamp()
        {
            State.LampOn = !State.LampOn;
            SaveAndRefreshHud();
            RebuildCareDock();
        }

        private static double GetBedHomeX(PetSpecies sp)
        {
            if (sp == PetSpecies.Bird) return 0.175;
            if (sp == PetSpecies.Cat) return 0.165;
            if (sp == PetSpecies.Dog) return 0.175;
            return 0.18;
        }

        private double GetFoodBowlX(PetSpecies sp)
        {
            return (sp == PetSpecies.Bird) ? 0.193 : 0.625;
        }

        private double GetWaterBowlX(PetSpecies sp)
        {
            return (sp == PetSpecies.Bird) ? 0.157 : 0.705;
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
                if (kind == "drop" || kind == "crumb")
                {
                    vx = (_rng.NextDouble() - 0.5) * 0.025;
                    vy = -0.015 + _rng.NextDouble() * 0.03;
                }
                else if (kind == "dust")
                {
                    vx = (_rng.NextDouble() - 0.5) * 0.06;
                    vy = -0.02 - _rng.NextDouble() * 0.02;
                }
                else if (kind == "mist")
                {
                    vx = (_rng.NextDouble() - 0.5) * 0.03;
                    vy = -0.055 - _rng.NextDouble() * 0.025;
                }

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

        // ---- Mouse / Drag-Drop Interaction ----
        private void OnSceneMouseDown(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(_scene);
            _pointerDownPos = p;
            _lastDragPos = p;

            // 1. Grab pet (supports both quick click = cuddle AND drag-drop anywhere!)
            if (_hitPet.Contains(p))
            {
                e.Handled = true;
                _pointerDownOnPet = true;
                _isDraggingPet = false;
                _dragVelX = 0;
                _dragVelY = 0;
                _scene.CaptureMouse();
                return;
            }

            // 2. Grab & toss toy directly
            if (_toyVisible && _hitToy.Contains(p))
            {
                e.Handled = true;
                _isDraggingToy = true;
                _toyBouncing = false;
                _dragVelX = 0;
                _dragVelY = 0;
                _scene.CaptureMouse();
                return;
            }

            // 3. Grab pull cord to open/close curtain
            if (_hitCord.Contains(p))
            {
                e.Handled = true;
                _isDraggingCord = true;
                _scene.CaptureMouse();
                return;
            }

            // 4. Clickable room elements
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
                    double dx = p.X - _lastDragPos.X;
                    double dy = p.Y - _lastDragPos.Y;
                    _dragVelX = dx * 0.03;
                    _dragVelY = dy * 0.03;

                    PetSpecies sp = State.GetSpecies();
                    double floorBaseY = h * 0.72 + h * 0.085;
                    if (sp == PetSpecies.Bird)
                    {
                        _petX = Math.Max(0.148, Math.Min(0.202, p.X / w));
                        double targetBase = _petAnchorYNorm * h;
                        _petYOffset = Math.Max(-80, Math.Min(35, p.Y - (h * 0.42)));
                        if (Math.Abs(targetBase) < 1) _petYOffset = 0;
                    }
                    else
                    {
                        _petX = Math.Max(0.075, Math.Min(0.925, p.X / w));
                        _catPerchTier = -1;
                        _targetCatTier = -1;
                        double minLift = -(floorBaseY - 46);
                        _petYOffset = Math.Max(minLift, Math.Min(0, p.Y - floorBaseY));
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
                _toyX = Math.Max(0.09, Math.Min(0.91, p.X / w));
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
                return;
            }
        }

        private void OnSceneMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_pointerDownOnPet)
            {
                e.Handled = true;
                bool wasDrag = _isDraggingPet;
                _pointerDownOnPet = false;
                _isDraggingPet = false;
                _scene.ReleaseMouseCapture();

                if (!wasDrag)
                {
                    TriggerPetCuddle();
                }
                else
                {
                    FinishPetDrop(e.GetPosition(_scene));
                }
                return;
            }

            if (_isDraggingToy)
            {
                e.Handled = true;
                _isDraggingToy = false;
                _toyBouncing = true;
                _toyVx = _dragVelX;
                _toyVy = _dragVelY;
                _scene.ReleaseMouseCapture();
                return;
            }

            if (_isDraggingCord)
            {
                e.Handled = true;
                _isDraggingCord = false;
                _scene.ReleaseMouseCapture();
                TriggerToggleCurtain();
                return;
            }
        }

        private void OnSceneLostCapture(object sender, MouseEventArgs e)
        {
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

            // User dropped pet — stay peacefully wherever placed with NO forced eating/drinking/playing!
            _targetX = _petX;
            _activity = PetActivity.Idle;
            _activityTimer = 3.2 + _rng.NextDouble() * 3.0;

            if (sp == PetSpecies.Cat && _petX >= 0.095 && _petX <= 0.245)
            {
                // Snap gently to the nearest cat tree tier if dropped over the cat tree!
                if (dropPt.Y < groundY - 108 * s)
                {
                    _catPerchTier = 2;
                    _targetCatTier = 2;
                    _petX = 0.165;
                    _targetX = 0.165;
                    _petYOffset = 0;
                    _petInAir = false;
                    _landingSquash = 0.7;
                    return;
                }
                if (dropPt.Y < groundY - 58 * s)
                {
                    _catPerchTier = 1;
                    _targetCatTier = 1;
                    _petX = 0.185;
                    _targetX = 0.185;
                    _petYOffset = 0;
                    _petInAir = false;
                    _landingSquash = 0.7;
                    return;
                }
                if (dropPt.Y < groundY - 18 * s)
                {
                    _catPerchTier = 0;
                    _targetCatTier = 0;
                    _petX = 0.155;
                    _targetX = 0.155;
                    _petYOffset = 0;
                    _petInAir = false;
                    _landingSquash = 0.6;
                    return;
                }
            }

            if (sp == PetSpecies.Bird)
            {
                _birdOnSwing = (dropPt.Y < h * 0.36);
                _petYOffset = 0;
                _petInAir = false;
                _landingSquash = 0.5;
                return;
            }

            // Ground drop with gentle gravity fall if released in mid-air
            _catPerchTier = -1;
            _targetCatTier = -1;
            if (_petYOffset < -3)
            {
                _petInAir = true;
                _petVy = 0;
            }
            else
            {
                _petYOffset = 0;
                _petInAir = false;
                _landingSquash = 0.65;
                SpawnBurst("dust", _petX, 0.80, 3);
            }
        }

        // ---- Simulation Tick (~30 fps) ----
        public override void OnFastTick()
        {
            double dt = 0.033;
            _animTime += dt;
            PetState st = State;
            PetSpecies sp = st.GetSpecies();

            // Sample real audio & bass energy from AudioVisualizerService
            if (_audio != null && Settings.PetReactToMusic)
            {
                float lvl, bass;
                _audio.SampleLevelAndBass(out lvl, out bass);
                _audioLevel = lvl;
                _audioBass = bass;
                _smoothBass = _smoothBass * 0.72f + bass * 0.28f;
                if (bass - _prevBass > 0.16f && bass > 0.22f)
                    _beatPulse = Math.Min(1.2, _beatPulse + 0.65);
                _prevBass = bass;
            }
            else
            {
                _audioLevel = 0;
                _audioBass = 0;
                _smoothBass *= 0.85f;
            }
            if (_beatPulse > 0.01) _beatPulse *= 0.86; else _beatPulse = 0;

            double targetMusic = IsMusicActive() ? 1.0 : 0.0;
            _musicEnergy += (targetMusic - _musicEnergy) * 0.08;

            // Smooth spring physics for curtain, cord, pom-pom, bird swing, squash & wiggle
            double goal = st.CurtainOpen ? 1.0 : 0.0;
            _curtainAnim += (goal - _curtainAnim) * 0.14;
            if (_cordPullBounce > 0.005) _cordPullBounce *= 0.84; else _cordPullBounce = 0;
            if (_happyWiggle > 0.005) _happyWiggle *= 0.92; else _happyWiggle = 0;
            if (_earTwitch > 0.005) _earTwitch *= 0.85; else _earTwitch = 0;
            if (_landingSquash > 0.005) _landingSquash *= 0.82; else _landingSquash = 0;
            if (_zoomieBurst > 0.01) _zoomieBurst -= dt; else _zoomieBurst = 0;

            // Dangling pom-pom pendulum on cat tree
            double pomAcc = -18.0 * _pomSwingPos - 2.6 * _pomSwingVel + Math.Sin(_animTime * 1.4) * 0.25;
            _pomSwingVel += pomAcc * dt;
            _pomSwingPos += _pomSwingVel * dt;

            // Bird swing pendulum
            double bsAcc = -14.0 * _birdSwingPos - 2.1 * _birdSwingVel + (IsMusicActive() ? Math.Sin(_animTime * 5.0) * _smoothBass * 2.4 : 0);
            _birdSwingVel += bsAcc * dt;
            _birdSwingPos += _birdSwingVel * dt;

            // Guinea pig popcorn hop gravity
            if (_popcornY < 0 || _popcornVy != 0)
            {
                _popcornY += _popcornVy * 14 * dt;
                _popcornVy += 10.5 * dt;
                if (_popcornY >= 0) { _popcornY = 0; _popcornVy = 0; _landingSquash = 0.6; }
            }

            // Gravity drop when pet released in mid-air
            if (_petInAir && !_isDraggingPet)
            {
                _petVy += 1150.0 * dt;
                _petYOffset += _petVy * dt;
                if (_petYOffset >= 0)
                {
                    _petYOffset = 0;
                    if (_petVy > 220)
                    {
                        _petVy = -_petVy * 0.24; // Soft plush cushion bounce
                        _landingSquash = 0.9;
                        SpawnBurst("dust", _petX, 0.80, 4);
                    }
                    else
                    {
                        _petVy = 0;
                        _petInAir = false;
                        _landingSquash = 0.6;
                    }
                }
            }

            // Blink & ear-twitch timers
            _blinkTimer -= dt;
            if (_blinkTimer <= 0)
            {
                _isBlinking = !_isBlinking;
                _blinkTimer = _isBlinking ? 0.13 : (2.3 + _rng.NextDouble() * 3.8);
            }
            _earTwitchTimer -= dt;
            if (_earTwitchTimer <= 0)
            {
                _earTwitch = 1.0;
                _earTwitchTimer = 3.5 + _rng.NextDouble() * 5.5;
            }

            // Smooth head tilt when curious or music playing
            double targetTilt = (_activity == PetActivity.Curious) ? ((_lastCursorNormX >= _petX ? 1 : -1) * 9.0)
                : (IsMusicActive() && _activity != PetActivity.Sleeping ? Math.Sin(_animTime * 4.5) * 6.0 * (0.4 + _smoothBass) : 0);
            _headTilt += (targetTilt - _headTilt) * 0.12;

            // Rain/snow droplets outside window
            for (int i = 0; i < _drops.Count; i++)
            {
                _drops[i].Y += _drops[i].Speed * dt * (IsSnowing() ? 0.24 : 1.0);
                if (IsRaining()) _drops[i].X -= dt * 0.12;
                else if (IsSnowing()) _drops[i].X += Math.Sin(_animTime * 1.4 + i) * dt * 0.04;
                if (_drops[i].Y > 1.0) { _drops[i].Y = -0.05; _drops[i].X = _rng.NextDouble() * 1.15; }
                if (_drops[i].X < -0.1) _drops[i].X = 1.05;
            }

            // Sunbeam dust motes
            for (int i = 0; i < _motes.Count; i++)
            {
                _motes[i].X += Math.Sin(_animTime * 0.4 + _motes[i].Phase) * dt * 0.008;
                _motes[i].Y += _motes[i].Speed * dt * 0.4;
                if (_motes[i].Y > 1.0) { _motes[i].Y = 0; _motes[i].X = _rng.NextDouble(); }
            }

            // Resting toy bounce physics
            if (_toyVisible && _toyBouncing && !_isDraggingToy)
            {
                _toyX += _toyVx * dt;
                _toyY += _toyVy * dt;
                _toyVy += 1.05 * dt;
                _toySpin += _toyVx * 8.0 * dt;
                if (_toyY > 0.785)
                {
                    _toyY = 0.785;
                    if (Math.Abs(_toyVy) > 0.08)
                    {
                        _toyVy = -Math.Abs(_toyVy) * 0.56;
                        _toyVx *= 0.85;
                    }
                    else
                    {
                        _toyVy = 0;
                        _toyVx *= 0.88;
                        if (Math.Abs(_toyVx) < 0.01) { _toyVx = 0; _toyBouncing = false; }
                    }
                }
                if (_toyX < 0.09) { _toyX = 0.09; _toyVx = Math.Abs(_toyVx) * 0.80; }
                if (_toyX > 0.89) { _toyX = 0.89; _toyVx = -Math.Abs(_toyVx) * 0.80; }
            }

            // Autonomous movement & activities (paused while user drags the pet!)
            if (!_isDraggingPet && !_petInAir)
            {
                if (sp == PetSpecies.Bird)
                {
                    _targetX = Math.Max(0.155, Math.Min(0.195, _targetX));
                    _petX = Math.Max(0.155, Math.Min(0.195, _petX));
                }
                else if (_catPerchTier >= 0)
                {
                    // Stay comfortably perched on chosen cat tree tier until pet decides to hop down
                }

                double moveSpeed = (_activity == PetActivity.Playing) ? (_zoomieBurst > 0 ? 0.28 : 0.17) : 0.09;
                if (sp == PetSpecies.GuineaPig) moveSpeed *= 0.62;
                else if (sp == PetSpecies.Dog) moveSpeed *= 0.92;
                else if (sp == PetSpecies.Bird) moveSpeed *= 0.50;

                double diff = _targetX - _petX;
                if (Math.Abs(diff) > 0.005)
                {
                    // Leave cat tree perch when walking away
                    if (sp == PetSpecies.Cat && _catPerchTier >= 0 && Math.Abs(_targetX - 0.175) > 0.08)
                    {
                        _catPerchTier = -1;
                        _petInAir = false;
                        _landingSquash = 0.55;
                    }
                    double step = Math.Sign(diff) * Math.Min(Math.Abs(diff), moveSpeed * dt);
                    _petX += step;
                    _facingRight = diff > 0;
                }
                else
                {
                    // Arrived at destination
                    if (sp == PetSpecies.Cat && _targetCatTier >= 0 && Math.Abs(_petX - 0.175) < 0.04)
                        _catPerchTier = _targetCatTier;

                    // When actively Eating or Drinking AT the bowl, gradually consume dish & restore need!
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
                            if (_eatSipTick > 0.55)
                            {
                                _eatSipTick = 0;
                                SpawnBurst("crumb", GetFoodBowlX(sp), sp == PetSpecies.Bird ? Math.Max(0.24, _petAnchorYNorm) : 0.75, 2);
                            }
                        }
                        else
                        {
                            _activityTimer = Math.Min(_activityTimer, 0.2);
                        }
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
                            if (_eatSipTick > 0.6)
                            {
                                _eatSipTick = 0;
                                SpawnBurst("ripple", GetWaterBowlX(sp), sp == PetSpecies.Bird ? Math.Max(0.24, _petAnchorYNorm) : 0.76, 1);
                            }
                        }
                        else
                        {
                            _activityTimer = Math.Min(_activityTimer, 0.2);
                        }
                    }
                    else if (_activity == PetActivity.Playing && _toyVisible && Math.Abs(_petX - _toyX) < 0.075 && sp != PetSpecies.Bird && !_toyBouncing)
                    {
                        // Playfully bat / nudge the toy across the room!
                        if (_rng.NextDouble() < 0.055)
                        {
                            _toyBouncing = true;
                            _toyVx = (_petX < 0.5 ? 1 : -1) * (0.16 + _rng.NextDouble() * 0.14);
                            _toyVy = -0.22 - _rng.NextDouble() * 0.08;
                            _targetX = Math.Max(0.14, Math.Min(0.82, _toyX + _toyVx * 0.6));
                            st.Happiness = Math.Min(100, st.Happiness + 2.5);
                            SpawnBurst("spark", _toyX, _toyY, 2);
                        }
                    }
                    else if (_activity == PetActivity.Playing && sp == PetSpecies.Cat && Math.Abs(_petX - 0.21) < 0.06 && _rng.NextDouble() < 0.05)
                    {
                        // Cat playfully bats the dangling cat-tree pom-pom!
                        _pomSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 5.8;
                    }
                }

                // Ambient particles
                if (_activity == PetActivity.Sleeping && _rng.NextDouble() < 0.025)
                    SpawnBurst("z", _petX + (_facingRight ? 0.02 : -0.02), Math.Max(0.10, _petAnchorYNorm - 0.09), 1);

                if (IsMusicActive() && _activity != PetActivity.Sleeping && _rng.NextDouble() < (0.015 + _smoothBass * 0.045))
                    SpawnBurst("note", _petX + 0.015, Math.Max(0.10, _petAnchorYNorm - 0.10), 1);

                // Vintage speaker emits quiet ambient notes on strong beats
                if (IsMusicActive() && _beatPulse > 0.5 && _rng.NextDouble() < 0.08 && _hitSpeaker.Width > 4 && _scene.ActualWidth > 10)
                    SpawnBurst("note", (_hitSpeaker.X + _hitSpeaker.Width * 0.5) / _scene.ActualWidth, _hitSpeaker.Y / _scene.ActualHeight, 1);

                _activityTimer -= dt;
                if (_activityTimer <= 0)
                    PickNextAutonomousActivity();
            }

            // Update floating particles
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

            // Gentle live stat updates every 10 seconds
            _lastDecayTick += dt;
            if (_lastDecayTick >= 10.0)
            {
                _lastDecayTick = 0;
                TickStats(10.0);
                RefreshTopHud();
            }

            _lastSaveTick += dt;
            if (_lastSaveTick >= 90.0)
            {
                _lastSaveTick = 0;
                st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
                if (_saveSettingsCallback != null) _saveSettingsCallback();
            }

            _scene.InvalidateVisual();
        }

        private void PickNextAutonomousActivity()
        {
            PetState st = State;
            PetSpecies sp = st.GetSpecies();
            bool day = IsDaytime();
            _targetCatTier = -1;
            _eatSipTick = 0;

            // 1. Genuine need: Hunger + Food in bowl -> pet walks over on its own!
            if (st.FoodBowlLevel > 6 && (st.Hunger < 70 || (st.Hunger < 92 && _rng.NextDouble() < 0.16)))
            {
                _activity = PetActivity.Eating;
                _targetX = GetFoodBowlX(sp);
                _activityTimer = 5.5 + _rng.NextDouble() * 2.5;
                RebuildCareDock();
                return;
            }

            // 2. Genuine need: Thirst + Water in bowl -> pet walks over on its own!
            if (st.WaterBowlLevel > 6 && (st.Thirst < 70 || (st.Thirst < 92 && _rng.NextDouble() < 0.15)))
            {
                _activity = PetActivity.Drinking;
                _targetX = GetWaterBowlX(sp);
                _activityTimer = 4.6 + _rng.NextDouble() * 2.0;
                RebuildCareDock();
                return;
            }

            // 3. Music reactivity (authentic head-bob, dancing, singing, tail-wags to actual beat!)
            if (IsMusicActive() && _activity != PetActivity.Sleeping && _rng.NextDouble() < 0.48)
            {
                _activity = PetActivity.MusicVibing;
                _targetX = (sp == PetSpecies.Bird) ? 0.175 : (0.34 + _rng.NextDouble() * 0.28);
                if (sp == PetSpecies.Bird) _birdOnSwing = (_rng.NextDouble() < 0.55);
                _activityTimer = 6.5 + _rng.NextDouble() * 4.0;
                RebuildCareDock();
                return;
            }

            // 4. Tiredness or cozy lights-out night -> sleep on bed / cat tree / floor cushion
            if (st.Energy < 34 || (!day && !st.LampOn && _rng.NextDouble() < 0.6))
            {
                _activity = PetActivity.Sleeping;
                if (sp == PetSpecies.Cat)
                {
                    double pick = _rng.NextDouble();
                    if (pick < 0.45) { _targetX = 0.165; _targetCatTier = 2; }
                    else if (pick < 0.72) { _targetX = 0.155; _targetCatTier = 0; }
                    else { _targetX = 0.55; _targetCatTier = -1; } // Cozy throw pillow near rug
                }
                else if (sp == PetSpecies.Bird)
                {
                    _targetX = 0.175;
                    _birdOnSwing = (_rng.NextDouble() < 0.35);
                }
                else
                {
                    _targetX = (_rng.NextDouble() < 0.68) ? GetBedHomeX(sp) : 0.55;
                }
                _activityTimer = 14.0 + _rng.NextDouble() * 10.0;
                RebuildCareDock();
                return;
            }

            // 5. Sunbeam sunbathing when curtains are open during day
            if (day && st.CurtainOpen && _rng.NextDouble() < 0.30)
            {
                _activity = PetActivity.Sunbathing;
                _targetX = (sp == PetSpecies.Bird) ? 0.175 : (0.34 + _rng.NextDouble() * 0.16);
                _activityTimer = 8.0 + _rng.NextDouble() * 6.0;
                RebuildCareDock();
                return;
            }

            // 6. Spontaneous play (toy / cat-tree pom-pom / bird swing / guinea pig popcorn)
            if (st.Energy > 45 && _rng.NextDouble() < 0.24)
            {
                _activity = PetActivity.Playing;
                if (sp == PetSpecies.Bird)
                {
                    _targetX = 0.175;
                    _birdOnSwing = true;
                    _birdSwingVel += (_rng.NextDouble() < 0.5 ? -1 : 1) * 4.5;
                }
                else if (sp == PetSpecies.Cat && _rng.NextDouble() < 0.35)
                {
                    _targetX = 0.21; // Bat dangling pom-pom!
                }
                else if (_toyVisible)
                {
                    _targetX = _toyX;
                    _zoomieBurst = (_rng.NextDouble() < 0.35) ? 2.5 : 0;
                }
                else
                {
                    _targetX = 0.32 + _rng.NextDouble() * 0.34;
                }
                if (sp == PetSpecies.GuineaPig && _popcornY == 0) _popcornVy = -1.8;
                _activityTimer = 5.5 + _rng.NextDouble() * 3.5;
                RebuildCareDock();
                return;
            }

            // 7. Rich organic micro-behaviors (Grooming, Stretching, Sniffing, Curious, Walking, Idle)
            double r = _rng.NextDouble();
            if (r < 0.18)
            {
                _activity = PetActivity.Grooming;
                _activityTimer = 4.2 + _rng.NextDouble() * 2.5;
            }
            else if (r < 0.30 && sp != PetSpecies.Bird)
            {
                _activity = PetActivity.Stretching;
                _activityTimer = 3.0 + _rng.NextDouble() * 1.4;
            }
            else if (r < 0.44 && sp != PetSpecies.Bird)
            {
                _activity = PetActivity.Sniffing;
                _targetX = 0.28 + _rng.NextDouble() * 0.44;
                _activityTimer = 4.0 + _rng.NextDouble() * 2.5;
            }
            else if (r < 0.58)
            {
                _activity = PetActivity.Curious;
                _facingRight = _lastCursorNormX >= _petX;
                _activityTimer = 2.8 + _rng.NextDouble() * 2.0;
            }
            else if (r < 0.80)
            {
                _activity = PetActivity.Walking;
                if (sp == PetSpecies.Bird)
                {
                    _birdOnSwing = (_rng.NextDouble() < 0.35);
                    _targetX = 0.155 + _rng.NextDouble() * 0.04;
                }
                else
                {
                    _targetX = 0.26 + _rng.NextDouble() * 0.48;
                }
                _activityTimer = 4.5 + _rng.NextDouble() * 3.5;
            }
            else
            {
                _activity = PetActivity.Idle;
                _activityTimer = 3.2 + _rng.NextDouble() * 3.0;
            }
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
                if (_activity == PetActivity.Sleeping)
                    st.Energy = Math.Min(100, st.Energy + hrs * 20.0);
                else if (_activity == PetActivity.Playing)
                    st.Energy = Math.Max(20, st.Energy - hrs * 3.8);
                else
                    st.Energy = Math.Max(22, st.Energy - hrs * 1.2);

                if (sunActive)
                {
                    st.Sunlight = Math.Min(100, st.Sunlight + hrs * 24.0);
                    st.PlantGrowth = Math.Min(100, st.PlantGrowth + hrs * 3.0);
                }
                else
                {
                    st.Sunlight = Math.Max(20, st.Sunlight - hrs * 0.9);
                }
            }
            st.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
        }

        private Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        private Color NightSafe(Color desired)
        {
            if (Theme.Id == "night-red")
            {
                double luma = (0.299 * desired.R + 0.587 * desired.G + 0.114 * desired.B) / 255.0;
                return Blend(Theme.Background, Theme.TextPrimary, Math.Min(0.92, luma));
            }
            if (Theme.Id == "mono-ink")
            {
                byte m = (byte)(0.299 * desired.R + 0.587 * desired.G + 0.114 * desired.B);
                return Color.FromRgb(m, m, m);
            }
            return desired;
        }

        private static Brush Solid(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Brush AlphaBrush(Color c, byte a)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        // ---- Rendering Canvas ----
        private sealed class PetSceneCanvas : FrameworkElement
        {
            private readonly PetWidget _o;
            public PetSceneCanvas(PetWidget owner)
            {
                _o = owner;
                Cursor = Cursors.Hand;
            }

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

                // 1. Calm Wall & Floor Architecture
                Color wallTop = _o.Blend(th.Background, th.Surface, 0.72);
                Color wallBot = _o.Blend(th.Background, th.Surface, 0.42);
                dc.DrawRectangle(new LinearGradientBrush(wallTop, wallBot, 90), null, new Rect(0, 0, w, floorY));

                Color floorTop = _o.Blend(th.Background, th.FlipCardEdge, 0.45);
                Color floorBot = _o.Blend(th.Background, th.Surface, 0.25);
                dc.DrawRectangle(new LinearGradientBrush(floorTop, floorBot, 90), null, new Rect(0, floorY, w, h - floorY));

                Pen plankPen = new Pen(AlphaBrush(th.Border, 105), 1.0);
                for (int i = 1; i <= 4; i++)
                {
                    double py = floorY + (h - floorY) * (i * 0.21);
                    dc.DrawLine(plankPen, new Point(0, py), new Point(w, py));
                }

                // Baseboard molding
                dc.DrawRectangle(Solid(_o.Blend(th.Background, th.Border, 0.75)), null, new Rect(0, floorY - 6 * s, w, 7 * s));
                dc.DrawLine(new Pen(AlphaBrush(th.TextMuted, 36), 1.0), new Point(0, floorY - 6 * s), new Point(w, floorY - 6 * s));

                // 2. Minimal Framed Wall Art (balanced on right wall)
                DrawWallArt(dc, w * 0.67, h * 0.20, w * 0.092, h * 0.16, th, s);

                // 3. Window + Dynamic Sky + Weather + Curtains + Pull Cord + Sill Plant
                Rect winRect = new Rect(w * 0.27, h * 0.13, w * 0.30, h * 0.37);
                _o._hitWindow = winRect;
                DrawWindowAndCurtains(dc, winRect, th, st, s, w, h, floorY);

                // 4. Soft Cozy Rug + Extra Floor Throw Pillow
                double rugW = w * 0.33;
                double rugH = Math.Max(18, h * 0.09);
                Rect rugRect = new Rect(w * 0.28, floorY + h * 0.06, rugW, rugH);
                dc.DrawEllipse(AlphaBrush(_o.Blend(th.Surface, th.AccentDim, 0.75), 185), new Pen(AlphaBrush(th.Border, 150), 1.2), new Point(rugRect.X + rugRect.Width / 2, rugRect.Y + rugRect.Height / 2), rugRect.Width / 2, rugRect.Height / 2);
                dc.DrawEllipse(null, new Pen(AlphaBrush(th.Accent, 52), 1.0), new Point(rugRect.X + rugRect.Width / 2, rugRect.Y + rugRect.Height / 2), rugRect.Width * 0.42, rugRect.Height * 0.38);

                // Cozy floor throw pillow on right edge of rug
                double pxPillow = w * 0.54;
                double pyPillow = groundY - 4 * s;
                dc.DrawRoundedRectangle(Solid(_o.Blend(th.SurfaceHover, th.AccentDim, 0.68)), new Pen(Solid(th.Border), 1.0), new Rect(pxPillow - 24 * s, pyPillow - 10 * s, 48 * s, 16 * s), 8 * s, 8 * s);
                dc.DrawEllipse(AlphaBrush(th.Accent, 95), null, new Point(pxPillow, pyPillow - 2 * s), 3.0 * s, 2.0 * s);

                // 5. Vintage Corner Speaker (pulses subtly to real bass audio!)
                DrawSpeaker(dc, w * 0.80, groundY, th, s);

                // 6. Floor Lamp (far right, curved swan-neck arm)
                DrawFloorLamp(dc, w * 0.895, groundY, th, st.LampOn, s);

                // 7. Little Floor Watering Can (next to plant/rug side, clickable!)
                DrawWateringCan(dc, w * 0.265, groundY, th, s);

                // 8. Food & Water Bowls (show real fill levels!)
                DrawBowls(dc, w, floorY + h * 0.075, sp, st, th, s);

                // 9. Dedicated Species Bed / Cat Tree / Bird Cage & Swing
                DrawSpeciesFurniture(dc, sp, w, floorY, th, s);

                // 10. Resting / tossed / draggable Toy
                if (_o._toyVisible && sp != PetSpecies.Bird)
                {
                    DrawToy(dc, w * _o._toyX, _o._toyBouncing ? h * _o._toyY : groundY - 7 * s, sp, th, s);
                }
                else
                {
                    _o._hitToy = Rect.Empty;
                }

                // 11. Pet Position, Shadow & Drawing (with drag-lift offset & squash/stretch!)
                double petPx = w * _o._petX;
                double basePetPy = GetPetAnchorY(sp, w, h, floorY, s);
                double drawPetPy = basePetPy + _o._petYOffset + _o._popcornY * s;
                _o._petAnchorYNorm = drawPetPy / Math.Max(1.0, h);
                _o._hitPet = new Rect(petPx - 58 * s, drawPetPy - 74 * s, 116 * s, 90 * s);

                // Shadow stays anchored on surface beneath pet and shrinks as pet lifts!
                if (sp != PetSpecies.Bird)
                {
                    double liftFactor = Math.Max(0.32, 1.0 - Math.Abs(_o._petYOffset) / 220.0);
                    dc.DrawEllipse(AlphaBrush(Colors.Black, (byte)(68 * liftFactor)), null, new Point(petPx, basePetPy + 4 * s), 30 * s * liftFactor, 6.2 * s * liftFactor);
                }

                DrawPet(dc, sp, petPx, drawPetPy, th, st, s);

                // 12. Subtle Mood Thought Bubble (only when something genuinely needs care)
                if (!_o._isDraggingPet)
                    DrawMoodBubble(dc, petPx, drawPetPy - 72 * s, th, st, s);

                // 13. Floating Particles
                DrawParticles(dc, w, h, th, s);
            }

            private static void GetBirdCageMetrics(double w, double h, double floorY, double s, out double cx, out double groundY, out double cageTop, out double cageW, out double cageH, out double perchY)
            {
                cx = w * 0.175;
                groundY = floorY + (h - floorY) * 0.25;
                cageW = 124 * s;
                cageH = 152 * s;
                double cageBottom = Math.Min(floorY - 22 * s, h * 0.56);
                cageTop = Math.Max(h * 0.17, cageBottom - cageH);
                cageH = cageBottom - cageTop;
                perchY = cageBottom - 54 * s;
            }

            private double GetPetAnchorY(PetSpecies sp, double w, double h, double floorY, double s)
            {
                double ps = s * 1.24;
                double groundY = floorY + (h - floorY) * 0.25;
                if (sp == PetSpecies.Bird)
                {
                    double cx, gy, cageTop, cageW, cageH, perchY;
                    GetBirdCageMetrics(w, h, floorY, s, out cx, out gy, out cageTop, out cageW, out cageH, out perchY);
                    if (_o._birdOnSwing)
                        return cageTop + 56 * s - 10 * ps + Math.Abs(_o._birdSwingPos) * 2.5 * s;
                    double hop = Math.Abs(Math.Sin(_o._animTime * 4.5)) * (_o._activity == PetActivity.Walking ? 8 * s : 1.5 * s);
                    return perchY - 12.0 * ps - hop;
                }
                if (sp == PetSpecies.Cat && _o._catPerchTier >= 0)
                {
                    if (_o._catPerchTier == 2) return groundY - 138 * s;
                    if (_o._catPerchTier == 1) return groundY - 82 * s;
                    return groundY - 18 * s; // inside lower cubby
                }
                return floorY + h * 0.085;
            }

            private void DrawWallArt(DrawingContext dc, double x, double y, double aw, double ah, ThemePalette th, double s)
            {
                if (aw < 28) return;
                Rect r = new Rect(x, y, aw, ah);
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), Math.Max(1.5, 2.5 * s)), r, 4 * s, 4 * s);
                Rect inner = new Rect(x + 6 * s, y + 6 * s, Math.Max(4, aw - 12 * s), Math.Max(4, ah - 12 * s));
                dc.DrawRectangle(Solid(_o.Blend(th.Background, th.SurfaceHover, 0.7)), null, inner);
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
                double sw = 38 * s;
                double sh = 54 * s;
                Rect r = new Rect(cx - sw / 2, groundY - sh, sw, sh);
                _o._hitSpeaker = new Rect(r.X - 6 * s, r.Y - 6 * s, r.Width + 12 * s, r.Height + 12 * s);

                // Subtle bass glow halo when audio is pulsing
                if (_o._smoothBass > 0.12f)
                {
                    byte ga = (byte)Math.Min(75, _o._smoothBass * 75);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(ga, th.Accent.R, th.Accent.G, th.Accent.B), Color.FromArgb(0, th.Accent.R, th.Accent.G, th.Accent.B)), null, new Point(cx, groundY - sh * 0.48), sw * 1.45, sh * 0.9);
                }

                // Wooden/minimal cabinet
                dc.DrawRoundedRectangle(Solid(_o.Blend(th.FlipCard, th.AccentDim, 0.35)), new Pen(Solid(th.Border), 1.3), r, 6 * s, 6 * s);
                // Top tweeter
                dc.DrawEllipse(Solid(th.Background), new Pen(Solid(th.Border), 0.9), new Point(cx, r.Y + sh * 0.25), 5.5 * s, 5.5 * s);
                // Main woofer pulsing live to bass!
                double pulse = 1.0 + _o._smoothBass * 0.18 + _o._beatPulse * 0.08;
                double wr = 11.5 * s * pulse;
                dc.DrawEllipse(Solid(th.Background), new Pen(AlphaBrush(th.TextMuted, 130), 1.1), new Point(cx, r.Y + sh * 0.66), wr, wr);
                dc.DrawEllipse(Solid(th.FlipCardEdge), null, new Point(cx, r.Y + sh * 0.66), 4.5 * s * pulse, 4.5 * s * pulse);
                // Tiny glowing status LED
                dc.DrawEllipse(Solid(_o.IsMusicActive() ? th.Accent : th.TextMuted), null, new Point(cx + sw * 0.3, r.Y + 7 * s), 1.6 * s, 1.6 * s);
            }

            private void DrawWateringCan(DrawingContext dc, double cx, double groundY, ThemePalette th, double s)
            {
                Color canC = _o.NightSafe(Color.FromRgb(118, 146, 128));
                _o._hitCan = new Rect(cx - 16 * s, groundY - 26 * s, 32 * s, 28 * s);
                // Body
                dc.DrawRoundedRectangle(Solid(canC), new Pen(AlphaBrush(th.Background, 140), 1.0), new Rect(cx - 9 * s, groundY - 15 * s, 16 * s, 14 * s), 3 * s, 3 * s);
                // Spout
                dc.DrawLine(new Pen(Solid(canC), Math.Max(2.0, 2.8 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(cx + 6 * s, groundY - 6 * s), new Point(cx + 15 * s, groundY - 16 * s));
                // Handle arc
                StreamGeometry hnd = new StreamGeometry();
                using (StreamGeometryContext ctx = hnd.Open())
                {
                    ctx.BeginFigure(new Point(cx - 9 * s, groundY - 13 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(cx - 16 * s, groundY - 8 * s), new Point(cx - 9 * s, groundY - 3 * s), true, false);
                }
                hnd.Freeze();
                dc.DrawGeometry(null, new Pen(Solid(canC), Math.Max(1.4, 2.0 * s)), hnd);
            }

            private void DrawWindowAndCurtains(DrawingContext dc, Rect r, ThemePalette th, PetState st, double s, double fullW, double fullH, double floorY)
            {
                bool day = _o.IsDaytime();
                bool golden = _o.IsGoldenHour();

                dc.DrawRoundedRectangle(Solid(_o.Blend(th.Background, th.Border, 0.9)), new Pen(Solid(th.FlipCardEdge), Math.Max(1.5, 2.2 * s)), new Rect(r.X - 6 * s, r.Y - 6 * s, r.Width + 12 * s, r.Height + 12 * s), 8 * s, 8 * s);

                Color skyTop = day ? (golden ? Color.FromRgb(66, 48, 52) : Color.FromRgb(56, 74, 96)) : Color.FromRgb(10, 12, 20);
                Color skyBot = day ? (golden ? Color.FromRgb(142, 92, 62) : Color.FromRgb(124, 134, 130)) : Color.FromRgb(22, 24, 34);
                skyTop = _o.NightSafe(skyTop);
                skyBot = _o.NightSafe(skyBot);

                dc.PushClip(new RectangleGeometry(r, 4 * s, 4 * s));
                dc.DrawRectangle(new LinearGradientBrush(skyTop, skyBot, 90), null, r);

                if (day)
                {
                    double sx = r.X + r.Width * 0.34;
                    double sy = r.Y + r.Height * (golden ? 0.62 : 0.31);
                    double sr = Math.Max(9, r.Height * 0.095);
                    Color sunC = _o.NightSafe(golden ? Color.FromRgb(226, 168, 108) : Color.FromRgb(234, 212, 162));
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(105, sunC.R, sunC.G, sunC.B), Color.FromArgb(0, sunC.R, sunC.G, sunC.B)), null, new Point(sx, sy), sr * 3.0, sr * 3.0);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(245, sunC.R, sunC.G, sunC.B), Color.FromArgb(195, sunC.R, sunC.G, sunC.B)), null, new Point(sx, sy), sr, sr);
                    double cxOff = (Math.Sin(_o._animTime * 0.08) * 0.09 + 0.68) * r.Width;
                    double cyBase = r.Y + r.Height * 0.43;
                    Brush cb = AlphaBrush(_o.NightSafe(Color.FromRgb(210, 206, 198)), 48);
                    double cw = r.Width * 0.24;
                    double ch = r.Height * 0.055;
                    StreamGeometry cloud = new StreamGeometry();
                    using (StreamGeometryContext ctx = cloud.Open())
                    {
                        ctx.BeginFigure(new Point(r.X + cxOff - cw * 0.5, cyBase + ch * 0.45), true, true);
                        ctx.BezierTo(new Point(r.X + cxOff - cw * 0.55, cyBase - ch * 0.6), new Point(r.X + cxOff - cw * 0.25, cyBase - ch * 0.8), new Point(r.X + cxOff - cw * 0.14, cyBase - ch * 0.35), true, false);
                        ctx.BezierTo(new Point(r.X + cxOff - cw * 0.04, cyBase - ch * 1.45), new Point(r.X + cxOff + cw * 0.24, cyBase - ch * 1.35), new Point(r.X + cxOff + cw * 0.28, cyBase - ch * 0.25), true, false);
                        ctx.BezierTo(new Point(r.X + cxOff + cw * 0.48, cyBase - ch * 0.35), new Point(r.X + cxOff + cw * 0.56, cyBase + ch * 0.35), new Point(r.X + cxOff + cw * 0.44, cyBase + ch * 0.45), true, false);
                    }
                    cloud.Freeze();
                    dc.DrawGeometry(cb, null, cloud);
                }
                else
                {
                    double mx = r.X + r.Width * 0.72;
                    double my = r.Y + r.Height * 0.28;
                    double mr = Math.Max(8, r.Height * 0.09);
                    Color moonC = _o.NightSafe(Color.FromRgb(208, 202, 188));
                    dc.DrawEllipse(AlphaBrush(moonC, 215), null, new Point(mx, my), mr, mr);
                    dc.DrawEllipse(Solid(skyTop), null, new Point(mx + mr * 0.42, my - mr * 0.18), mr * 0.9, mr * 0.9);
                    for (int i = 0; i < 12; i++)
                    {
                        double stx = r.X + ((i * 73) % 97) / 100.0 * r.Width;
                        double sty = r.Y + ((i * 41) % 68) / 100.0 * r.Height;
                        double tw = 0.4 + 0.6 * (Math.Sin(_o._animTime * 1.6 + i * 2.1) * 0.5 + 0.5);
                        dc.DrawEllipse(AlphaBrush(moonC, (byte)(tw * 165)), null, new Point(stx, sty), 1.3 * s, 1.3 * s);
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
                dc.DrawGeometry(AlphaBrush(th.Background, day ? (byte)130 : (byte)185), null, hills);

                if (_o.IsRaining())
                {
                    Pen rp = new Pen(AlphaBrush(_o.NightSafe(Color.FromRgb(176, 194, 210)), 115), Math.Max(1.0, 1.2 * s));
                    for (int i = 0; i < _o._drops.Count; i++)
                    {
                        WeatherDrop d = _o._drops[i];
                        double dx = r.X + d.X * r.Width;
                        double dy = r.Y + d.Y * r.Height;
                        dc.DrawLine(rp, new Point(dx, dy), new Point(dx - 4 * s, dy + d.Len * r.Height));
                    }
                }
                else if (_o.IsSnowing())
                {
                    Brush sb = AlphaBrush(_o.NightSafe(Color.FromRgb(215, 220, 226)), 150);
                    for (int i = 0; i < _o._drops.Count; i++)
                    {
                        WeatherDrop d = _o._drops[i];
                        dc.DrawEllipse(sb, null, new Point(r.X + d.X * r.Width, r.Y + d.Y * r.Height), 1.8 * s, 1.8 * s);
                    }
                }
                else if (_o.IsFoggy())
                {
                    dc.DrawRectangle(AlphaBrush(th.TextMuted, 48), null, r);
                }

                Pen mp = new Pen(Solid(th.FlipCardEdge), Math.Max(2.2, 4.0 * s));
                dc.DrawLine(mp, new Point(r.X + r.Width / 2, r.Y), new Point(r.X + r.Width / 2, r.Bottom));
                dc.DrawLine(mp, new Point(r.X, r.Y + r.Height / 2), new Point(r.Right, r.Y + r.Height / 2));

                double openF = Math.Max(0.0, Math.Min(1.0, _o._curtainAnim));
                double curtW = r.Width * (0.505 - openF * 0.365);
                Color curtBase = _o.Blend(th.Surface, th.AccentDim, 0.85);
                Color curtFold = _o.Blend(curtBase, th.Background, 0.42);
                DrawCurtainSide(dc, r.X, r.Y, curtW, r.Height, curtBase, curtFold, true);
                DrawCurtainSide(dc, r.Right - curtW, r.Y, curtW, r.Height, curtBase, curtFold, false);
                dc.Pop();

                dc.DrawRoundedRectangle(Solid(th.TextMuted), null, new Rect(r.X - 18 * s, r.Y - 12 * s, r.Width + 36 * s, Math.Max(3.5, 5.5 * s)), 3 * s, 3 * s);
                dc.DrawEllipse(Solid(th.Accent), null, new Point(r.X - 20 * s, r.Y - 9.5 * s), 4.5 * s, 4.5 * s);
                dc.DrawEllipse(Solid(th.Accent), null, new Point(r.Right + 20 * s, r.Y - 9.5 * s), 4.5 * s, 4.5 * s);

                Rect sill = new Rect(r.X - 12 * s, r.Bottom + 1 * s, r.Width + 24 * s, Math.Max(6, 9 * s));
                dc.DrawRoundedRectangle(Solid(_o.Blend(th.Surface, th.FlipCardEdge, 0.85)), new Pen(Solid(th.Border), 1.0), sill, 3 * s, 3 * s);
                DrawSillPlant(dc, r.X + 26 * s, sill.Y, st.PlantGrowth, th, s);

                double cordX = r.Right + 16 * s;
                double cordTop = r.Y - 7 * s;
                double pullOffset = Math.Sin(_o._cordPullBounce * Math.PI * 2.5) * 14 * s * _o._cordPullBounce + (st.CurtainOpen ? 10 * s : 0);
                double cordBot = r.Bottom + 46 * s + pullOffset;
                _o._hitCord = new Rect(cordX - 18 * s, cordTop, 36 * s, cordBot - cordTop + 26 * s);

                Pen cordPen = new Pen(Solid(th.Accent), Math.Max(1.4, 2.0 * s));
                dc.DrawLine(cordPen, new Point(cordX, cordTop), new Point(cordX, cordBot));
                for (double by = cordTop + 14 * s; by < cordBot - 8 * s; by += 14 * s)
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(cordX, by), 2.1 * s, 2.1 * s);
                dc.DrawRoundedRectangle(Solid(th.Accent), new Pen(Solid(th.Background), 1.0), new Rect(cordX - 5 * s, cordBot - 2 * s, 10 * s, 14 * s), 5 * s, 5 * s);

                if (openF > 0.12)
                {
                    Color beamColor = day
                        ? _o.NightSafe(golden ? Color.FromRgb(220, 152, 92) : Color.FromRgb(224, 198, 146))
                        : _o.NightSafe(Color.FromRgb(140, 156, 184));
                    byte maxA = (byte)(openF * (day ? (golden ? 44 : 38) : 16));
                    StreamGeometry beam = new StreamGeometry();
                    using (StreamGeometryContext ctx = beam.Open())
                    {
                        ctx.BeginFigure(new Point(r.X + curtW * 0.65, r.Y + 4 * s), true, true);
                        ctx.LineTo(new Point(r.Right - curtW * 0.65, r.Y + 4 * s), true, false);
                        ctx.LineTo(new Point(r.Right + fullW * 0.14, floorY + fullH * 0.12), true, false);
                        ctx.LineTo(new Point(r.X + fullW * 0.01, floorY + fullH * 0.12), true, false);
                    }
                    beam.Freeze();
                    dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(maxA, beamColor.R, beamColor.G, beamColor.B), Color.FromArgb(0, beamColor.R, beamColor.G, beamColor.B), 90), null, beam);

                    if (day && openF > 0.35)
                    {
                        Brush mb = AlphaBrush(beamColor, (byte)(openF * 95));
                        for (int i = 0; i < _o._motes.Count; i++)
                        {
                            DustMote m = _o._motes[i];
                            double mx = r.X + m.X * (r.Width * 1.15);
                            double my = r.Y + m.Y * (floorY + fullH * 0.08 - r.Y);
                            dc.DrawEllipse(mb, null, new Point(mx, my), m.Radius * s, m.Radius * s);
                        }
                    }
                }
            }

            private static void DrawCurtainSide(DrawingContext dc, double x, double y, double cw, double ch, Color baseC, Color foldC, bool isLeft)
            {
                dc.DrawRectangle(Solid(baseC), null, new Rect(x, y, cw, ch));
                int pleats = Math.Max(2, (int)(cw / 16));
                double pw = cw / pleats;
                for (int i = 0; i < pleats; i++)
                {
                    if (i % 2 == 1)
                        dc.DrawRectangle(AlphaBrush(foldC, 120), null, new Rect(x + i * pw, y, pw * 0.55, ch));
                }
                double edgeX = isLeft ? x + cw - 2 : x;
                dc.DrawRectangle(AlphaBrush(foldC, 180), null, new Rect(edgeX, y, 2, ch));
            }

            private void DrawSillPlant(DrawingContext dc, double cx, double sillY, double growth, ThemePalette th, double s)
            {
                _o._hitPlant = new Rect(cx - 18 * s, sillY - 44 * s, 36 * s, 46 * s);
                Color potC = _o.NightSafe(Color.FromRgb(148, 96, 72));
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
                dc.DrawRoundedRectangle(Solid(_o.Blend(potC, th.TextPrimary, 0.12)), null, new Rect(cx - 11.5 * s, sillY - 17 * s, 23 * s, 4 * s), 2 * s, 2 * s);

                Color leafC = _o.NightSafe(Color.FromRgb(106, 146, 114));
                double sway = Math.Sin(_o._animTime * 1.1) * 1.6 * s;
                int leaves = 2 + (int)(growth / 25.0);
                for (int i = 0; i < leaves; i++)
                {
                    double side = (i % 2 == 0 ? -1 : 1);
                    double lift = 10 * s + i * 4.5 * s;
                    double reach = (6 + (i % 3) * 3) * s;
                    dc.DrawEllipse(AlphaBrush(leafC, 210), null, new Point(cx + side * reach + sway, sillY - 18 * s - lift * 0.7), 6.2 * s, 3.2 * s);
                }
                if (growth >= 85)
                {
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(cx + sway, sillY - 36 * s), 3.4 * s, 3.4 * s);
                }
            }

            private void DrawFloorLamp(DrawingContext dc, double x, double baseY, ThemePalette th, bool on, double s)
            {
                _o._hitLamp = new Rect(x - 36 * s, baseY - 175 * s, 72 * s, 180 * s);

                if (on)
                {
                    double breathe = 1.0 + Math.Sin(_o._animTime * 1.3) * 0.04;
                    Color glow = _o.NightSafe(Color.FromRgb(228, 178, 108));
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(64, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B)), null, new Point(x - 10 * s, baseY - 115 * s), 130 * s * breathe, 130 * s * breathe);
                }

                Pen pole = new Pen(Solid(th.TextMuted), Math.Max(2.0, 3.2 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawEllipse(Solid(th.FlipCardEdge), new Pen(Solid(th.Border), 1.0), new Point(x, baseY), 20 * s, 5.5 * s);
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
                dc.DrawGeometry(Solid(on ? _o.Blend(th.Accent, th.Surface, 0.25) : th.FlipCard), new Pen(Solid(th.Border), 1.2), shade);
                if (on)
                    dc.DrawEllipse(Solid(_o.NightSafe(Color.FromRgb(236, 206, 152))), null, new Point(x - 18 * s, baseY - 112 * s), 7 * s, 3 * s);
            }

            private void DrawBowls(DrawingContext dc, double w, double y, PetSpecies sp, PetState st, ThemePalette th, double s)
            {
                if (sp == PetSpecies.Bird)
                {
                    _o._hitFoodBowl = Rect.Empty;
                    _o._hitWaterBowl = Rect.Empty;
                    return;
                }

                double fx = w * 0.625;
                double wx = w * 0.705;
                dc.DrawRoundedRectangle(AlphaBrush(th.FlipCardEdge, 145), null, new Rect(fx - 26 * s, y - 4 * s, (wx - fx) + 52 * s, 20 * s), 6 * s, 6 * s);

                _o._hitFoodBowl = new Rect(fx - 24 * s, y - 24 * s, 48 * s, 36 * s);
                _o._hitWaterBowl = new Rect(wx - 24 * s, y - 24 * s, 48 * s, 36 * s);

                // Food bowl (scales clearly from empty 0% -> heaped 100%)
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), 1.2), new Rect(fx - 17 * s, y - 5 * s, 34 * s, 14 * s), 5 * s, 5 * s);
                dc.DrawEllipse(Solid(th.Background), null, new Point(fx, y - 5 * s), 13 * s, 4.2 * s);
                if (st.FoodBowlLevel > 3)
                {
                    double frac = Math.Max(0.15, Math.Min(1.0, st.FoodBowlLevel / 100.0));
                    Color foodC = sp == PetSpecies.Rabbit ? _o.NightSafe(Color.FromRgb(196, 120, 74)) :
                                  sp == PetSpecies.GuineaPig ? _o.NightSafe(Color.FromRgb(112, 150, 108)) :
                                  _o.NightSafe(Color.FromRgb(166, 122, 82));
                    dc.DrawEllipse(Solid(foodC), null, new Point(fx, y - (4.5 + frac * 2.5) * s), 12.8 * s * (0.45 + frac * 0.55), (2.2 + frac * 4.2) * s);
                }

                // Water bowl (scales clearly from dry 0% -> brimming 100%)
                dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(th.Border), 1.2), new Rect(wx - 17 * s, y - 5 * s, 34 * s, 14 * s), 5 * s, 5 * s);
                dc.DrawEllipse(Solid(th.Background), null, new Point(wx, y - 5 * s), 13 * s, 4.2 * s);
                if (st.WaterBowlLevel > 3)
                {
                    double frac = Math.Max(0.18, Math.Min(1.0, st.WaterBowlLevel / 100.0));
                    Color waterC = _o.NightSafe(Color.FromRgb(108, 142, 166));
                    dc.DrawEllipse(AlphaBrush(waterC, (byte)(120 + frac * 80)), null, new Point(wx, y - 5 * s), 12.8 * s * (0.45 + frac * 0.55), 4.0 * s * (0.55 + frac * 0.45));
                    if (frac > 0.4)
                        dc.DrawEllipse(AlphaBrush(th.TextPrimary, 55), null, new Point(wx - 3 * s, y - 5.5 * s), 4 * s, 1.1 * s);
                }
            }

            private void DrawSpeciesFurniture(DrawingContext dc, PetSpecies sp, double w, double floorY, ThemePalette th, double s)
            {
                double cx = w * 0.17;
                double groundY = floorY + (ActualHeight - floorY) * 0.25;
                _o._hitPom = Rect.Empty;

                if (sp == PetSpecies.Cat)
                {
                    Color postC = _o.Blend(th.Surface, th.AccentDim, 0.72);
                    Color plushC = _o.Blend(th.FlipCard, th.TextMuted, 0.14);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 58 * s, groundY - 8 * s, 116 * s, 14 * s), 5 * s, 5 * s);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 46 * s, groundY - 58 * s, 60 * s, 50 * s), 7 * s, 7 * s);
                    dc.DrawEllipse(Solid(th.Background), null, new Point(cx - 16 * s, groundY - 30 * s), 16 * s, 18 * s);
                    dc.DrawRoundedRectangle(Solid(postC), new Pen(Solid(th.Border), 1.0), new Rect(cx + 22 * s, groundY - 80 * s, 14 * s, 72 * s), 4 * s, 4 * s);
                    // Subtle sisal wraps
                    for (int wy = 1; wy <= 5; wy++)
                        dc.DrawLine(new Pen(AlphaBrush(th.Border, 120), 1.0), new Point(cx + 23 * s, groundY - 12 * wy * s), new Point(cx + 35 * s, groundY - 12 * wy * s));
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 16 * s, groundY - 88 * s, 68 * s, 10 * s), 4 * s, 4 * s);
                    dc.DrawRoundedRectangle(Solid(postC), new Pen(Solid(th.Border), 1.0), new Rect(cx - 8 * s, groundY - 134 * s, 14 * s, 48 * s), 4 * s, 4 * s);
                    dc.DrawRoundedRectangle(Solid(plushC), new Pen(Solid(th.Accent), 1.0), new Rect(cx - 44 * s, groundY - 146 * s, 88 * s, 18 * s), 9 * s, 9 * s);
                    // Interactive swinging pom-pom toy
                    double sway = Math.Sin(_o._pomSwingPos) * 14 * s;
                    double pomX = cx + 32 * s + sway;
                    double pomY = groundY - 52 * s - Math.Abs(sway) * 0.16;
                    _o._hitPom = new Rect(pomX - 14 * s, pomY - 14 * s, 28 * s, 28 * s);
                    dc.DrawLine(new Pen(Solid(th.TextMuted), 1.0), new Point(cx + 32 * s, groundY - 78 * s), new Point(pomX, pomY));
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(pomX, pomY), 5.2 * s, 5.2 * s);
                }
                else if (sp == PetSpecies.Dog)
                {
                    // Wide Plush Orthopedic Dog Cushion Bed + Little Bone Toy!
                    Color bedBase = _o.Blend(th.SurfaceHover, th.AccentDim, 0.72);
                    dc.DrawRoundedRectangle(Solid(bedBase), new Pen(Solid(th.Border), 1.5), new Rect(cx - 64 * s, groundY - 22 * s, 128 * s, 32 * s), 16 * s, 16 * s);
                    dc.DrawEllipse(Solid(th.FlipCard), new Pen(AlphaBrush(th.Accent, 78), 1.1), new Point(cx, groundY - 12 * s), 48 * s, 10 * s);
                    // Subtle bone chew beside bed
                    double bx = cx + 56 * s;
                    double by = groundY - 2 * s;
                    Brush boneB = Solid(_o.NightSafe(Color.FromRgb(206, 198, 182)));
                    dc.DrawRoundedRectangle(boneB, null, new Rect(bx - 10 * s, by - 3 * s, 20 * s, 6 * s), 2 * s, 2 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx - 10 * s, by - 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx - 10 * s, by + 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx + 10 * s, by - 2.5 * s), 3.4 * s, 3.4 * s);
                    dc.DrawEllipse(boneB, null, new Point(bx + 10 * s, by + 2.5 * s), 3.4 * s, 3.4 * s);
                }
                else if (sp == PetSpecies.Bird)
                {
                    double bcx, bGroundY, cageTop, cageW, cageH, perchY;
                    GetBirdCageMetrics(w, ActualHeight, floorY, s, out bcx, out bGroundY, out cageTop, out cageW, out cageH, out perchY);
                    double left = bcx - cageW / 2;
                    double standX = left - 26 * s;
                    double cageBottom = cageTop + cageH;
                    Color wireC = _o.Blend(th.TextMuted, th.Accent, 0.38);
                    Pen standPen = new Pen(Solid(th.TextMuted), Math.Max(2.0, 3.0 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

                    dc.DrawEllipse(Solid(th.FlipCardEdge), new Pen(Solid(th.Border), 1.2), new Point(standX + 18 * s, bGroundY), 38 * s, 7.5 * s);
                    dc.DrawLine(standPen, new Point(standX, bGroundY - 2 * s), new Point(standX, cageTop - 22 * s));
                    StreamGeometry arch = new StreamGeometry();
                    using (StreamGeometryContext ctx = arch.Open())
                    {
                        ctx.BeginFigure(new Point(standX, cageTop - 22 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(standX, cageTop - 62 * s), new Point(bcx, cageTop - 28 * s), true, false);
                    }
                    arch.Freeze();
                    dc.DrawGeometry(null, standPen, arch);
                    dc.DrawLine(new Pen(Solid(wireC), Math.Max(1.4, 2.0 * s)), new Point(bcx, cageTop - 28 * s), new Point(bcx, cageTop));
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx, cageTop - 28 * s), 3.0 * s, 3.0 * s);

                    dc.DrawRoundedRectangle(AlphaBrush(th.Background, 72), new Pen(Solid(wireC), Math.Max(1.5, 1.9 * s)), new Rect(left, cageTop, cageW, cageH), cageW / 2, 46 * s);
                    for (int i = 1; i < 6; i++)
                    {
                        double bx = left + cageW * i / 6.0;
                        dc.DrawLine(new Pen(AlphaBrush(wireC, 118), 1.0), new Point(bx, cageTop + 14 * s), new Point(bx, cageBottom - 18 * s));
                    }

                    // Hanging wooden swing inside upper dome
                    double swAngle = Math.Sin(_o._birdSwingPos) * 14 * s;
                    double swY = cageTop + 56 * s;
                    dc.DrawLine(new Pen(AlphaBrush(wireC, 190), 1.0), new Point(bcx - 12 * s, cageTop + 14 * s), new Point(bcx - 12 * s + swAngle, swY));
                    dc.DrawLine(new Pen(AlphaBrush(wireC, 190), 1.0), new Point(bcx + 12 * s, cageTop + 14 * s), new Point(bcx + 12 * s + swAngle, swY));
                    dc.DrawRoundedRectangle(Solid(_o.NightSafe(Color.FromRgb(160, 122, 84))), null, new Rect(bcx - 16 * s + swAngle, swY, 32 * s, 4.5 * s), 2 * s, 2 * s);
                    // Tiny bell at top of swing
                    dc.DrawEllipse(Solid(th.Accent), null, new Point(bcx + swAngle * 0.25, cageTop + 26 * s), 3.0 * s, 3.4 * s);

                    dc.DrawRoundedRectangle(Solid(th.FlipCardEdge), new Pen(Solid(wireC), 1.4), new Rect(left - 2 * s, cageBottom - 18 * s, cageW + 4 * s, 20 * s), 6 * s, 6 * s);
                    dc.DrawRoundedRectangle(Solid(_o.NightSafe(Color.FromRgb(152, 114, 78))), new Pen(AlphaBrush(th.Background, 140), 0.8), new Rect(left + 7 * s, perchY, cageW - 14 * s, 5.5 * s), 2.5 * s, 2.5 * s);

                    // Seed cup (right) & Water cup (left) visually reflecting bowl levels!
                    PetState st = _o.State;
                    _o._hitFoodBowl = new Rect(left + cageW - 34 * s, cageBottom - 54 * s, 26 * s, 28 * s);
                    _o._hitWaterBowl = new Rect(left + 8 * s, cageBottom - 54 * s, 26 * s, 28 * s);
                    dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(wireC), 0.9), new Rect(left + cageW - 29 * s, cageBottom - 42 * s, 16 * s, 9 * s), 3 * s, 3 * s);
                    if (st.FoodBowlLevel > 4)
                        dc.DrawEllipse(Solid(_o.NightSafe(Color.FromRgb(178, 138, 86))), null, new Point(left + cageW - 21 * s, cageBottom - 42 * s), 6 * s * (0.4 + st.FoodBowlLevel / 166.0), 2.6 * s);
                    dc.DrawRoundedRectangle(Solid(th.FlipCard), new Pen(Solid(wireC), 0.9), new Rect(left + 13 * s, cageBottom - 42 * s, 16 * s, 9 * s), 3 * s, 3 * s);
                    if (st.WaterBowlLevel > 4)
                        dc.DrawEllipse(AlphaBrush(_o.NightSafe(Color.FromRgb(108, 142, 166)), 195), null, new Point(left + 21 * s, cageBottom - 42 * s), 6 * s * (0.4 + st.WaterBowlLevel / 166.0), 2.5 * s);
                }
                else if (sp == PetSpecies.Chihuahua)
                {
                    Color bedRim = _o.Blend(th.SurfaceHover, th.AccentDim, 0.65);
                    dc.DrawRoundedRectangle(Solid(bedRim), new Pen(Solid(th.Border), 1.4), new Rect(cx - 56 * s, groundY - 18 * s, 112 * s, 28 * s), 14 * s, 14 * s);
                    dc.DrawEllipse(Solid(th.FlipCard), new Pen(AlphaBrush(th.Accent, 70), 1.0), new Point(cx, groundY - 11 * s), 42 * s, 9 * s);
                }
                else if (sp == PetSpecies.GuineaPig)
                {
                    Color hutC = _o.NightSafe(Color.FromRgb(126, 98, 72));
                    dc.DrawRoundedRectangle(Solid(hutC), new Pen(Solid(th.Border), 1.2), new Rect(cx - 50 * s, groundY - 46 * s, 82 * s, 50 * s), 22 * s, 22 * s);
                    dc.DrawRoundedRectangle(Solid(th.Background), null, new Rect(cx - 24 * s, groundY - 26 * s, 30 * s, 30 * s), 15 * s, 15 * s);
                    Pen hay = new Pen(AlphaBrush(_o.NightSafe(Color.FromRgb(186, 156, 92)), 195), 2.0);
                    for (int i = 0; i < 6; i++)
                        dc.DrawLine(hay, new Point(cx + 38 * s + i * 3.5 * s, groundY + 2 * s), new Point(cx + 32 * s + i * 5 * s, groundY - 12 * s - (i % 2) * 5 * s));
                }
                else // Rabbit
                {
                    Color nestC = _o.Blend(th.SurfaceHover, th.AccentDim, 0.8);
                    dc.DrawEllipse(Solid(nestC), new Pen(Solid(th.Border), 1.4), new Point(cx, groundY - 4 * s), 54 * s, 16 * s);
                    dc.DrawEllipse(Solid(th.FlipCard), null, new Point(cx, groundY - 6 * s), 40 * s, 10 * s);
                    dc.DrawRoundedRectangle(Solid(_o.NightSafe(Color.FromRgb(192, 114, 68))), null, new Rect(cx + 42 * s, groundY - 5 * s, 18 * s, 6 * s), 3 * s, 3 * s);
                }
            }

            private void DrawToy(DrawingContext dc, double tx, double ty, PetSpecies sp, ThemePalette th, double s)
            {
                _o._hitToy = new Rect(tx - 16 * s, ty - 16 * s, 32 * s, 32 * s);
                dc.PushTransform(new TranslateTransform(tx, ty));
                dc.PushTransform(new RotateTransform(_o._toySpin * 57.3));

                if (sp == PetSpecies.Dog)
                {
                    Color ballC = _o.NightSafe(Color.FromRgb(176, 152, 102));
                    dc.DrawEllipse(Solid(ballC), new Pen(Solid(th.Background), 1.0), new Point(0, 0), 8.5 * s, 8.5 * s);
                    dc.DrawLine(new Pen(AlphaBrush(th.TextPrimary, 130), 1.3 * s), new Point(-6 * s, -4 * s), new Point(6 * s, 4 * s));
                }
                else if (sp == PetSpecies.Cat)
                {
                    dc.DrawEllipse(Solid(th.Accent), new Pen(Solid(th.Background), 1.0), new Point(0, 0), 8.5 * s, 8.5 * s);
                    dc.DrawLine(new Pen(AlphaBrush(th.Background, 175), 1.1 * s), new Point(-5 * s, -2 * s), new Point(5 * s, 2 * s));
                    dc.DrawLine(new Pen(AlphaBrush(th.Background, 145), 1.0 * s), new Point(-2 * s, -6 * s), new Point(3 * s, 5 * s));
                }
                else
                {
                    dc.DrawEllipse(Solid(th.Accent), new Pen(Solid(th.Background), 1.0), new Point(0, 0), 8.0 * s, 8.0 * s);
                    dc.DrawEllipse(AlphaBrush(th.TextPrimary, 120), null, new Point(-2 * s, -2 * s), 2.5 * s, 2.5 * s);
                }
                dc.Pop();
                dc.Pop();
            }

            private void DrawPet(DrawingContext dc, PetSpecies sp, double px, double py, ThemePalette th, PetState st, double s)
            {
                s = s * 1.24;
                Color coat = _o.NightSafe(st.ResolveCoatColor(th));
                Color dark = _o.Blend(coat, th.Background, 0.45);
                Color innerEar = _o.NightSafe(Color.FromRgb(186, 134, 126));

                bool dragging = _o._isDraggingPet;
                bool sleeping = !dragging && (_o._activity == PetActivity.Sleeping);
                bool sunbathing = !dragging && (_o._activity == PetActivity.Sunbathing);
                bool grooming = !dragging && (_o._activity == PetActivity.Grooming);
                bool stretching = !dragging && (_o._activity == PetActivity.Stretching);
                bool sniffing = !dragging && (_o._activity == PetActivity.Sniffing);
                bool eatingOrDrink = !dragging && (_o._activity == PetActivity.Eating || _o._activity == PetActivity.Drinking);
                bool vibing = !dragging && (_o._activity == PetActivity.MusicVibing || (_o.IsMusicActive() && !sleeping));
                bool walking = !dragging && (Math.Abs(_o._targetX - _o._petX) > 0.008);
                bool happy = _o._happyWiggle > 0.1 || _o._activity == PetActivity.Playing || sunbathing;
                bool closedEyes = !dragging && (sleeping || _o._isBlinking || sunbathing);

                double breathe = Math.Sin(_o._animTime * (sleeping ? 1.8 : 3.2)) * 1.5 * s;
                double musicBounce = vibing ? (Math.Abs(Math.Sin(_o._animTime * 8.5)) * (2.6 + _o._smoothBass * 5.2 + _o._beatPulse * 2.5) * s * Math.Max(0.35, _o._musicEnergy)) : 0;
                double walkCycle = walking ? Math.Sin(_o._animTime * (sp == PetSpecies.Dog ? 12.0 : 14.0)) : 0;
                double dir = _o._facingRight ? 1.0 : -1.0;

                // Squash & stretch on landing / dragging
                double scaleX = 1.0 + _o._landingSquash * 0.14 - (dragging ? 0.08 : 0);
                double scaleY = 1.0 - _o._landingSquash * 0.12 + (dragging ? 0.11 : 0);
                double dragSway = dragging ? Math.Sin(_o._animTime * 10.0) * 6.0 : 0;

                dc.PushTransform(new TranslateTransform(px, py - musicBounce));
                if (Math.Abs(dragSway) > 0.01) dc.PushTransform(new RotateTransform(dragSway));
                dc.PushTransform(new ScaleTransform(dir * scaleX, scaleY));

                Brush coatB = Solid(coat);
                Brush eyeB = Solid(th.Background);
                Pen lineP = new Pen(Solid(dark), Math.Max(1.0, 1.4 * s));

                double earFlick = _o._earTwitch * Math.Sin(_o._animTime * 42.0) * 3.0 * s;

                if (sp == PetSpecies.Cat)
                {
                    double tailWave = Math.Sin(_o._animTime * (vibing ? 9.0 : (happy ? 5.5 : 2.1))) * (stretching ? 2.5 : 7.5) * s;
                    StreamGeometry tail = new StreamGeometry();
                    using (StreamGeometryContext ctx = tail.Open())
                    {
                        ctx.BeginFigure(new Point(-18 * s, -12 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(-36 * s, (stretching ? -36 : -22) * s + tailWave), new Point(-28 * s, (stretching ? -44 : -36) * s + tailWave), true, false);
                    }
                    tail.Freeze();
                    dc.DrawGeometry(null, new Pen(coatB, Math.Max(3.5, 6.2 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail);

                    // Animated little paws
                    if (!sleeping)
                    {
                        double pOff = dragging ? 6 * s : walkCycle * 5 * s;
                        double fReach = stretching ? 10 * s : 0;
                        dc.DrawRoundedRectangle(coatB, lineP, new Rect(-13 * s - pOff * 0.6, -4 * s + (dragging ? 4 * s : 0), 6.5 * s, 8 * s), 3 * s, 3 * s);
                        dc.DrawRoundedRectangle(coatB, lineP, new Rect(7 * s + pOff * 0.6 + fReach, -4 * s + (dragging ? 4 * s : 0), 6.5 * s, 8 * s), 3 * s, 3 * s);
                    }

                    // Body (longer/lower during cozy stretch!)
                    dc.DrawEllipse(coatB, lineP, new Point(0, (stretching ? -10 : -14) * s + breathe * 0.4), (sleeping || stretching ? 25 : 21) * s, (sleeping ? 12.5 : (stretching ? 10 : 14)) * s + breathe * 0.45);

                    double hx = sleeping ? 12 * s : (stretching ? 18 * s : 15 * s);
                    double hy = sleeping ? -17 * s : ((stretching ? -21 : -28) * s + (eatingOrDrink ? 10 * s : 0) + (sniffing ? 8 * s : 0));

                    dc.PushTransform(new TranslateTransform(hx, hy));
                    dc.PushTransform(new RotateTransform(_o._headTilt));
                    DrawTriangleEar(dc, -9 * s, -8 * s, -12 * s + earFlick, -22 * s, -1 * s, -13 * s, coatB, innerEar);
                    DrawTriangleEar(dc, 1 * s, -13 * s, 10 * s - earFlick * 0.6, -23 * s, 11 * s, -7 * s, coatB, innerEar);
                    dc.DrawEllipse(coatB, lineP, new Point(0, 0), 13 * s, 12 * s);
                    if (dragging)
                        DrawSurprisedFace(dc, 3 * s, -1 * s, eyeB, innerEar, s);
                    else
                        DrawEyesAndNose(dc, 3 * s, -1 * s, closedEyes, eyeB, innerEar, s);
                    // Grooming paw raised to face!
                    if (grooming)
                    {
                        double pawBob = Math.Sin(_o._animTime * 9.0) * 3.0 * s;
                        dc.DrawEllipse(coatB, lineP, new Point(8 * s, 4 * s + pawBob), 4.5 * s, 3.8 * s);
                    }
                    dc.Pop();
                    dc.Pop();
                }
                else if (sp == PetSpecies.Dog)
                {
                    // Happy sweeping wagging tail
                    double wag = Math.Sin(_o._animTime * (vibing ? 16 : (happy ? 13 : 4.2))) * 10 * s;
                    StreamGeometry tail = new StreamGeometry();
                    using (StreamGeometryContext ctx = tail.Open())
                    {
                        ctx.BeginFigure(new Point(-21 * s, -16 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(-36 * s, -22 * s + wag * 0.6), new Point(-33 * s, -34 * s + wag), true, false);
                    }
                    tail.Freeze();
                    dc.DrawGeometry(null, new Pen(coatB, Math.Max(3.5, 6.0 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail);

                    // Four bouncy paws
                    if (!sleeping)
                    {
                        double lp = dragging ? 6 * s : walkCycle * 5.5 * s;
                        double stretchOut = stretching ? 11 * s : 0;
                        dc.DrawRoundedRectangle(coatB, lineP, new Rect(-16 * s - lp * 0.6, -5 * s + (dragging ? 4 * s : 0), 7 * s, 11 * s), 3.2 * s, 3.2 * s);
                        dc.DrawRoundedRectangle(coatB, lineP, new Rect(9 * s + lp * 0.6 + stretchOut, -5 * s + (dragging ? 4 * s : 0), 7 * s, 11 * s), 3.2 * s, 3.2 * s);
                    }

                    // Friendly solid body
                    dc.DrawEllipse(coatB, lineP, new Point(0, (stretching ? -12 : -15) * s + breathe * 0.4), (sleeping ? 26 : 24) * s, (sleeping ? 13.5 : (stretching ? 11.5 : 14.5)) * s + breathe * 0.45);
                    // Cozy accent collar + tiny brass tag
                    dc.DrawRoundedRectangle(Solid(th.Accent), null, new Rect(8 * s, -23 * s, 11 * s, 5 * s), 2.5 * s, 2.5 * s);
                    dc.DrawEllipse(Solid(th.TextPrimary), null, new Point(15 * s, -16 * s), 2.4 * s, 2.4 * s);

                    double hx = sleeping ? 14 * s : (stretching ? 21 * s : 17 * s);
                    double hy = sleeping ? -19 * s : ((stretching ? -22 : -30) * s + (eatingOrDrink ? 10 * s : 0) + (sniffing ? 8 * s : 0));

                    dc.PushTransform(new TranslateTransform(hx, hy));
                    dc.PushTransform(new RotateTransform(_o._headTilt));
                    // Back floppy ear
                    dc.DrawEllipse(Solid(dark), null, new Point(9 * s, -1 * s + earFlick * 0.4), 4.8 * s, 9.5 * s);
                    // Snout + head
                    dc.DrawEllipse(coatB, lineP, new Point(0, 0), 13.5 * s, 12.5 * s);
                    dc.DrawEllipse(coatB, lineP, new Point(10 * s, 3 * s), 7.5 * s, 5.5 * s);
                    // Front floppy ear
                    dc.DrawEllipse(Solid(dark), lineP, new Point(-9 * s, 1 * s - earFlick * 0.4), 5.2 * s, 10.5 * s);
                    if (dragging)
                        DrawSurprisedFace(dc, 5 * s, -2 * s, eyeB, dark, s);
                    else
                        DrawEyesAndNose(dc, 5 * s, -2 * s, closedEyes, eyeB, dark, s);
                    // Happy tongue peeking out when vibing/playing!
                    if ((happy || vibing) && !sleeping && !eatingOrDrink && !dragging)
                        dc.DrawEllipse(Solid(innerEar), null, new Point(12 * s, 7.5 * s), 2.6 * s, 3.8 * s);
                    dc.Pop();
                    dc.Pop();
                }
                else if (sp == PetSpecies.Bird)
                {
                    double wingFlutter = Math.Sin(_o._animTime * (vibing ? 20 : (grooming ? 12 : 6))) * (vibing ? 3.8 : 2.2) * s;
                    dc.DrawRoundedRectangle(Solid(dark), null, new Rect(-20 * s, -6 * s, 14 * s, 6 * s), 3 * s, 3 * s);
                    dc.DrawEllipse(coatB, lineP, new Point(0, -8 * s + breathe * 0.3), 14 * s, 12 * s);
                    dc.DrawEllipse(Solid(dark), null, new Point(-3 * s, -7 * s + wingFlutter * 0.4), 9 * s, 5.5 * s);
                    StreamGeometry beak = new StreamGeometry();
                    using (StreamGeometryContext ctx = beak.Open())
                    {
                        ctx.BeginFigure(new Point(13 * s, -12 * s), true, true);
                        ctx.LineTo(new Point(21 * s, -9 * s), true, false);
                        ctx.LineTo(new Point(13 * s, -6 * s), true, false);
                    }
                    beak.Freeze();
                    dc.DrawGeometry(Solid(th.Accent), null, beak);
                    dc.DrawEllipse(AlphaBrush(innerEar, 130), null, new Point(9.5 * s, -7.8 * s), 2.1 * s, 1.4 * s);
                    if (closedEyes)
                    {
                        StreamGeometry be = new StreamGeometry();
                        using (StreamGeometryContext ctx = be.Open())
                        {
                            ctx.BeginFigure(new Point(4.8 * s, -11.2 * s), false, false);
                            ctx.QuadraticBezierTo(new Point(7.5 * s, -9.2 * s), new Point(10.2 * s, -11.2 * s), true, false);
                        }
                        be.Freeze();
                        dc.DrawGeometry(null, new Pen(eyeB, 1.4 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, be);
                    }
                    else
                    {
                        dc.DrawEllipse(eyeB, null, new Point(7.5 * s, -11 * s), dragging ? 2.6 * s : 2.1 * s, dragging ? 2.6 * s : 2.1 * s);
                    }
                    Pen legP = new Pen(Solid(th.Accent), 1.6 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(legP, new Point(-3 * s, 3 * s), new Point(-3 * s, 12.5 * s));
                    dc.DrawLine(legP, new Point(4 * s, 3 * s), new Point(4 * s, 12.5 * s));
                    dc.DrawLine(legP, new Point(-5.5 * s, 12.5 * s), new Point(-0.5 * s, 12.5 * s));
                    dc.DrawLine(legP, new Point(1.5 * s, 12.5 * s), new Point(6.5 * s, 12.5 * s));
                }
                else if (sp == PetSpecies.Chihuahua)
                {
                    double wag = Math.Sin(_o._animTime * (vibing ? 18 : (happy ? 15 : 4.5))) * 7.5 * s;
                    dc.DrawLine(new Pen(coatB, 4.2 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(-17 * s, -12 * s), new Point(-24 * s, -24 * s + wag));
                    dc.DrawEllipse(coatB, lineP, new Point(0, -11 * s + breathe * 0.3), 18 * s, 11 * s);
                    double lp = dragging ? 4 * s : walkCycle * 4.5 * s;
                    dc.DrawRoundedRectangle(coatB, null, new Rect(-12 * s - lp * 0.5, -3 * s + (dragging ? 4 * s : 0), 5 * s, 8 * s), 2 * s, 2 * s);
                    dc.DrawRoundedRectangle(coatB, null, new Rect(7 * s + lp * 0.5, -3 * s + (dragging ? 4 * s : 0), 5 * s, 8 * s), 2 * s, 2 * s);

                    double hx = 14 * s, hy = sleeping ? -16 * s : -24 * s + (eatingOrDrink ? 9 * s : 0) + (sniffing ? 7 * s : 0);
                    dc.PushTransform(new TranslateTransform(hx, hy));
                    dc.PushTransform(new RotateTransform(_o._headTilt));
                    DrawTriangleEar(dc, -10 * s, -6 * s, -18 * s + earFlick, -26 * s, -2 * s, -11 * s, coatB, innerEar);
                    DrawTriangleEar(dc, 2 * s, -11 * s, 16 * s - earFlick * 0.6, -27 * s, 11 * s, -5 * s, coatB, innerEar);
                    dc.DrawEllipse(coatB, lineP, new Point(0, 0), 11.5 * s, 11 * s);
                    if (dragging)
                        DrawSurprisedFace(dc, 3 * s, -1 * s, eyeB, dark, s);
                    else
                        DrawEyesAndNose(dc, 3 * s, -1 * s, closedEyes, eyeB, dark, s);
                    dc.Pop();
                    dc.Pop();
                }
                else if (sp == PetSpecies.GuineaPig)
                {
                    double waddle = walking ? Math.Sin(_o._animTime * 16.0) * 3.0 : 0;
                    dc.PushTransform(new RotateTransform(waddle));
                    dc.DrawEllipse(coatB, lineP, new Point(0, -10 * s + breathe * 0.5), 24 * s, 14 * s);
                    dc.DrawEllipse(AlphaBrush(dark, 115), null, new Point(-6 * s, -12 * s), 10 * s, 9 * s);
                    dc.DrawEllipse(Solid(dark), null, new Point(8 * s, -20 * s + earFlick * 0.35), 5.5 * s, 4 * s);
                    double twitch = Math.Sin(_o._animTime * (sniffing ? 20.0 : 9.0)) * 0.9 * s;
                    if (dragging)
                        DrawSurprisedFace(dc, 15 * s, -12 * s, eyeB, innerEar, s);
                    else
                        DrawEyesAndNose(dc, 15 * s, -12 * s + twitch * 0.3, closedEyes, eyeB, innerEar, s);
                    dc.Pop();
                }
                else // Rabbit
                {
                    dc.DrawEllipse(Solid(th.TextPrimary), null, new Point(-20 * s, -11 * s), 6.5 * s, 6.5 * s);
                    double hop = (walking || _o._activity == PetActivity.Playing) ? Math.Abs(Math.Sin(_o._animTime * 8.5)) * -10 * s : 0;
                    dc.DrawEllipse(coatB, lineP, new Point(0, -12 * s + hop + breathe * 0.4), 19 * s, 13 * s);
                    double hx = 13 * s, hy = (sleeping ? -17 * s : -26 * s) + hop + (eatingOrDrink ? 8 * s : 0);
                    double earTilt = sleeping ? -8 * s : (grooming ? -10 * s : 0);
                    dc.PushTransform(new TranslateTransform(hx, hy));
                    dc.PushTransform(new RotateTransform(_o._headTilt));
                    dc.DrawEllipse(coatB, lineP, new Point(-6 * s + earTilt + earFlick * 0.4, -18 * s), 4.5 * s, 13 * s);
                    dc.DrawEllipse(Solid(innerEar), null, new Point(-6 * s + earTilt + earFlick * 0.4, -18 * s), 2.1 * s, 8.5 * s);
                    dc.DrawEllipse(coatB, lineP, new Point(3 * s + earTilt * 0.6 - earFlick * 0.3, -19 * s), 4.5 * s, 13.5 * s);
                    dc.DrawEllipse(Solid(innerEar), null, new Point(3 * s + earTilt * 0.6 - earFlick * 0.3, -19 * s), 2.1 * s, 8.8 * s);
                    dc.DrawEllipse(coatB, lineP, new Point(0, 0), 12 * s, 11 * s);
                    if (dragging)
                        DrawSurprisedFace(dc, 3 * s, -1 * s, eyeB, innerEar, s);
                    else
                        DrawEyesAndNose(dc, 3 * s, -1 * s, closedEyes, eyeB, innerEar, s);
                    dc.Pop();
                    dc.Pop();
                }

                dc.Pop(); // scale
                if (Math.Abs(dragSway) > 0.01) dc.Pop();
                dc.Pop(); // translate
            }

            private static void DrawTriangleEar(DrawingContext dc, double x1, double y1, double x2, double y2, double x3, double y3, Brush outer, Color inner)
            {
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(x1, y1), true, true);
                    ctx.LineTo(new Point(x2, y2), true, false);
                    ctx.LineTo(new Point(x3, y3), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(outer, null, g);

                StreamGeometry ig = new StreamGeometry();
                using (StreamGeometryContext ctx = ig.Open())
                {
                    double cx = (x1 + x2 + x3) / 3.0;
                    double cy = (y1 + y2 + y3) / 3.0;
                    ctx.BeginFigure(new Point((x1 + cx) * 0.5, (y1 + cy) * 0.5), true, true);
                    ctx.LineTo(new Point((x2 + cx) * 0.5, (y2 + cy) * 0.5), true, false);
                    ctx.LineTo(new Point((x3 + cx) * 0.5, (y3 + cy) * 0.5), true, false);
                }
                ig.Freeze();
                dc.DrawGeometry(AlphaBrush(inner, 185), null, ig);
            }

            private static void DrawSurprisedFace(DrawingContext dc, double cx, double cy, Brush eyeB, Color noseC, double s)
            {
                dc.DrawEllipse(eyeB, null, new Point(cx - 3.6 * s, cy - 1 * s), 2.5 * s, 2.7 * s);
                dc.DrawEllipse(eyeB, null, new Point(cx + 3.6 * s, cy - 1 * s), 2.5 * s, 2.7 * s);
                dc.DrawEllipse(Solid(noseC), null, new Point(cx + 0.5 * s, cy + 3.2 * s), 1.9 * s, 1.5 * s);
            }

            private static void DrawEyesAndNose(DrawingContext dc, double cx, double cy, bool closed, Brush eyeB, Color noseC, double s)
            {
                if (closed)
                {
                    Pen ep = new Pen(eyeB, Math.Max(1.2, 1.5 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    StreamGeometry le = new StreamGeometry();
                    using (StreamGeometryContext ctx = le.Open())
                    {
                        ctx.BeginFigure(new Point(cx - 5.5 * s, cy - 0.5 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(cx - 3.2 * s, cy + 1.8 * s), new Point(cx - 1.0 * s, cy - 0.5 * s), true, false);
                    }
                    le.Freeze();
                    dc.DrawGeometry(null, ep, le);

                    StreamGeometry re = new StreamGeometry();
                    using (StreamGeometryContext ctx = re.Open())
                    {
                        ctx.BeginFigure(new Point(cx + 1.5 * s, cy - 0.5 * s), false, false);
                        ctx.QuadraticBezierTo(new Point(cx + 3.8 * s, cy + 1.8 * s), new Point(cx + 6.0 * s, cy - 0.5 * s), true, false);
                    }
                    re.Freeze();
                    dc.DrawGeometry(null, ep, re);
                }
                else
                {
                    dc.DrawEllipse(eyeB, null, new Point(cx - 3.5 * s, cy - 1 * s), 2.0 * s, 2.2 * s);
                    dc.DrawEllipse(eyeB, null, new Point(cx + 3.5 * s, cy - 1 * s), 2.0 * s, 2.2 * s);
                }
                dc.DrawEllipse(Solid(noseC), null, new Point(cx + 0.5 * s, cy + 3.2 * s), 2.0 * s, 1.5 * s);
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
                if (need == "sun")
                    dc.DrawEllipse(Solid(th.Accent), null, center, 4.5 * s, 4.5 * s);
                else if (need == "water")
                    dc.DrawEllipse(Solid(_o.NightSafe(Color.FromRgb(118, 154, 178))), null, center, 3.8 * s, 4.5 * s);
                else if (need == "food")
                    dc.DrawRoundedRectangle(Solid(th.Accent), null, new Rect(center.X - 5 * s, center.Y - 2 * s, 10 * s, 5 * s), 2 * s, 2 * s);
                else
                    dc.DrawEllipse(null, new Pen(Solid(th.Accent), 1.8 * s), center, 4.5 * s, 4.5 * s);
            }

            private void DrawParticles(DrawingContext dc, double w, double h, ThemePalette th, double s)
            {
                for (int i = 0; i < _o._particles.Count; i++)
                {
                    Particle pt = _o._particles[i];
                    double fade = 1.0 - (pt.Life / pt.MaxLife);
                    byte a = (byte)Math.Max(0, Math.Min(230, fade * 220));
                    double px = pt.X * w;
                    double py = pt.Y * h;

                    if (pt.Kind == "heart")
                    {
                        Color hc = _o.NightSafe(Color.FromRgb(206, 128, 122));
                        Brush hb = AlphaBrush(hc, a);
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
                        dc.DrawEllipse(null, new Pen(AlphaBrush(_o.NightSafe(Color.FromRgb(128, 166, 192)), a), 1.2 * s), new Point(px, py), rr, rr * 0.35);
                    }
                    else if (pt.Kind == "drop" || pt.Kind == "mist")
                    {
                        dc.DrawEllipse(AlphaBrush(_o.NightSafe(Color.FromRgb(128, 166, 192)), a), null, new Point(px, py), 2.1 * pt.Size * s, 2.8 * pt.Size * s);
                    }
                    else if (pt.Kind == "dust")
                    {
                        dc.DrawEllipse(AlphaBrush(th.TextMuted, (byte)(a * 0.65)), null, new Point(px, py), 3.2 * pt.Size * s, 2.2 * pt.Size * s);
                    }
                    else
                    {
                        dc.DrawEllipse(AlphaBrush(th.Accent, a), null, new Point(px, py), 2.5 * pt.Size * s, 2.5 * pt.Size * s);
                    }
                }
            }
        }
    }
}
