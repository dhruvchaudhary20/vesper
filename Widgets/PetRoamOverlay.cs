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
    public sealed class RoamPlatform
    {
        public WidgetKind Kind;
        public Rect Bounds;
        public bool IsPetRoom;
        public bool IsScreenFloor;
        public bool IsSubLedge;
        public bool HasBorder;
        public VisualizerWidget VisWidget;
        public MusicWidget MusicWidget;
    }

    public sealed class PetRoamOverlay : Canvas
    {
        private enum RoamState
        {
            Hidden,
            Emerging,
            Returning,
            Standing,
            Walking,
            Jumping,
            Falling,
            ClimbingWall,
            VisWheelRunning,
            VisBubbleOrbit,
            VisBarRiding,
            VisWaveSurfing,
            BirdSoaring,
            ApproachingNibble,
            NibblingUI,
            HeadbuttingPlay,
            Dragging,
            Sleeping,
            MusicVibing,
            Curious
        }

        private sealed class OverlayParticle
        {
            public double X, Y, Vx, Vy, Life, MaxLife, Size;
            public string Kind;
        }

        private readonly AudioVisualizerService _audio;
        private readonly PetRigState _rig = new PetRigState();
        private readonly PetActorVisual _actor;
        private readonly List<OverlayParticle> _particles = new List<OverlayParticle>();
        private readonly Dictionary<WidgetKind, DateTime> _interactCooldowns = new Dictionary<WidgetKind, DateTime>();
        private readonly Random _rng = new Random();

        private ThemePalette _theme = ThemePalette.GetById("obsidian-warm");
        private AppSettings _settings = new AppSettings();
        private bool _musicPlaying;
        private float _audioLevel;
        private float _smoothBass;
        private float _prevBass;
        private double _beatPulse;
        private double _musicEnergy;
        private float _cpuPercent;
        private WeatherData _weather = new WeatherData();

        private RoamState _state = RoamState.Hidden;
        private double _x;
        private double _y;
        private double _vx;
        private double _vy;
        private double _targetX;
        private double _scale = 1.15;
        private bool _facingRight = true;
        private double _animTime;
        private double _stateTimer = 3.0;
        private double _blinkTimer = 3.2;
        private bool _isBlinking;
        private double _earTwitch;
        private double _earTimer = 4.0;
        private double _landingSquash;
        private double _prevX;
        private double _lastCursorX;
        private double _lastCursorY;
        private double _bodyAngleDeg; // Used for wall-climbing (-90 / +90), wave-surfing slope, hamster wheel tilt!
        private int _climbSide; // -1 left wall, +1 right wall
        private double _wheelAngleRad = Math.PI * 0.5;
        private double _wheelRunPhase;
        private double _wheelDir = 1.0;
        private double _prevVisSurfaceY;
        private double _flyTargetX;
        private double _flyTargetY;
        private double _glideCycle;
        private bool _returningThroughDoor;
        private bool _centerSpinMode;
        private double _nibbleStartX;
        private double _nibbleStartY;
        private double _nibbleTargetX;
        private double _nibbleTargetY;
        private double _nibbleApproachT;
        private WidgetKind _pendingNibbleKind;

        // Play/Pause button popped out as a real physics ball!
        private readonly PlayBallVisual _playBallVisual;
        private bool _playBallActive;
        private bool _pbReturning;
        private bool _pbIsPlaying;
        private double _pbX, _pbY, _pbVx, _pbVy, _pbRadius = 20, _pbAngle, _pbSquash, _pbLife, _pbKickCooldown;
        private Rect _pbBounds;
        private Point _pbHomeCenter;
        private double _pbCooldown;
        private MusicWidget _musicWidget;
        private Rect _musicCardRect = Rect.Empty;
        private bool _musicHasBorder;
        private Point _headbuttTarget;
        private double _headbuttTimer;
        private bool _headbuttStruck;

        private Rect _roomCardRect;
        private RoamPlatform _currentPlatform;
        private RoamPlatform _jumpTarget;

        // Drag state
        private bool _pointerDown;
        private bool _isDragging;
        private Point _downPos;
        private Point _lastDragPos;
        private double _dragVelX;

        public event Action ReturnedHome;
        public event Action<double> ReturnedHomeAt;
        public event Action<WidgetKind> RealActionRequested;
        public event Action PetStatsSaved;
        public Func<WidgetKind, Point?> TryNibbleCallback;

        public bool IsActive { get { return _state != RoamState.Hidden; } }

        public PetRoamOverlay(AudioVisualizerService audio)
        {
            _audio = audio;
            Background = null;
            ClipToBounds = true;

            _actor = new PetActorVisual(this);
            _actor.MouseLeftButtonDown += OnActorMouseDown;
            _actor.MouseMove += OnActorMouseMove;
            _actor.MouseLeftButtonUp += OnActorMouseUp;
            _actor.LostMouseCapture += OnActorLostCapture;
            Children.Add(_actor);

            _playBallVisual = new PlayBallVisual(this);
            _playBallVisual.Visibility = Visibility.Collapsed;
            _playBallVisual.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            _playBallVisual.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_playBallActive && !_pbReturning)
                {
                    if (RealActionRequested != null) RealActionRequested(WidgetKind.Music);
                    _pbIsPlaying = !_pbIsPlaying;
                    _pbVy = -220;
                    _pbVx += (_rng.NextDouble() < 0.5 ? -1 : 1) * 140;
                    _pbSquash = 0.65;
                    SpawnBurst("spark", _pbX, _pbY, 3);
                }
            };
            Children.Add(_playBallVisual);
        }

        public void UpdateMusicSurface(MusicWidget mw, Rect cardRect, bool hasBorder)
        {
            if (_musicWidget != null && _musicWidget != mw && _playBallActive)
                RestorePlayBallImmediate();
            _musicWidget = mw;
            _musicCardRect = cardRect;
            _musicHasBorder = hasBorder;
            if (_playBallActive && !_pbReturning)
            {
                double ow = Math.Max(200, ActualWidth);
                double oh = Math.Max(200, ActualHeight);
                _pbBounds = (hasBorder && !cardRect.IsEmpty) ? cardRect : new Rect(0, 0, ow, oh);
            }
        }

        private void RestorePlayBallImmediate()
        {
            if (_musicWidget != null) _musicWidget.PetRestorePlayButton();
            _playBallActive = false;
            _pbReturning = false;
            _playBallVisual.Visibility = Visibility.Collapsed;
        }

        private bool _manualForceOut;
        private bool _lastFreeRoamSetting = true;

        public void Configure(ThemePalette theme, AppSettings settings)
        {
            _theme = theme ?? ThemePalette.GetById("obsidian-warm");
            AppSettings next = settings ?? new AppSettings();
            bool turnedOff = (_lastFreeRoamSetting && !next.PetFreeRoam);
            _lastFreeRoamSetting = next.PetFreeRoam;
            _settings = next;
            if (turnedOff && IsActive && !_manualForceOut)
                ForceReturnHome();
        }

        public void UpdateMedia(MediaSnapshot snap) { _musicPlaying = (snap != null && snap.HasSession && snap.IsPlaying); }
        public void UpdateWeather(WeatherData data) { if (data != null) _weather = data; }
        public void UpdateStats(SystemStatsSnapshot stats) { if (stats != null) _cpuPercent = stats.CpuPercent; }

        public void BeginExitFromRoom(Rect roomCardRect, double doorNormY)
        {
            _roomCardRect = roomCardRect;
            _x = roomCardRect.Right - 10;
            _y = roomCardRect.Top + roomCardRect.Height * doorNormY;
            _prevX = _x;
            _vx = 110;
            _vy = 0;
            _facingRight = true;
            _bodyAngleDeg = 0;
            _returningThroughDoor = false;
            _centerSpinMode = false;
            _state = RoamState.Emerging;
            _stateTimer = 0.85;
            _currentPlatform = null;
            _rig.TailInitialized = false;
            UpdateActorBounds();
        }

        // Seamless live drag handoff straight from PetWidget!
        public void BeginExternalDrag(Point overlayPt)
        {
            _manualForceOut = true;
            _x = Math.Max(22, Math.Min(Math.Max(200, ActualWidth) - 22, overlayPt.X));
            _y = Math.Max(46, Math.Min(Math.Max(200, ActualHeight) - 4, overlayPt.Y + 18));
            _prevX = _x;
            _lastDragPos = overlayPt;
            _dragVelX = 0;
            _bodyAngleDeg = 0;
            _returningThroughDoor = false;
            _centerSpinMode = false;
            _currentPlatform = null;
            _state = RoamState.Dragging;
            _actor.Clip = null;
            _rig.TailInitialized = false;
            UpdateActorBounds();
            _actor.InvalidateVisual();
        }

        public void UpdateExternalDrag(Point overlayPt)
        {
            if (_state != RoamState.Dragging) return;
            double dx = overlayPt.X - _lastDragPos.X;
            _dragVelX = dx * 8.0;
            _x = Math.Max(22, Math.Min(Math.Max(200, ActualWidth) - 22, overlayPt.X));
            _y = Math.Max(46, Math.Min(Math.Max(200, ActualHeight) - 4, overlayPt.Y + 18));
            if (Math.Abs(dx) > 1.2) _facingRight = dx > 0;
            _lastDragPos = overlayPt;
            UpdateActorBounds();
        }

        public void EndExternalDrag(Point overlayPt, List<RoamPlatform> platforms)
        {
            if (_state != RoamState.Dragging) return;
            HandleDropAt(overlayPt, platforms);
        }

        public void ForceReturnHome()
        {
            if (_state == RoamState.Hidden) return;
            _state = RoamState.Hidden;
            _bodyAngleDeg = 0;
            _returningThroughDoor = false;
            _centerSpinMode = false;
            _manualForceOut = false;
            _actor.Clip = null;
            _actor.InvalidateVisual();
            RestorePlayBallImmediate();
            if (ReturnedHome != null) ReturnedHome();
        }

        public void CallHome(Rect roomCardRect)
        {
            _roomCardRect = roomCardRect;
            if (!IsActive) return;
            _state = RoamState.Returning;
            _returningThroughDoor = false;
            _centerSpinMode = false;
            _currentPlatform = null;
            _bodyAngleDeg = 0;
            _stateTimer = 8.0;
        }

        private void HandleDropAt(Point dropPt, List<RoamPlatform> platforms)
        {
            _returningThroughDoor = false;
            _centerSpinMode = false;
            // 1. Dropped back inside its Pet Room card -> return straight inside room!
            if (!_roomCardRect.IsEmpty && _roomCardRect.Contains(dropPt.X, dropPt.Y))
            {
                double normX = (dropPt.X - _roomCardRect.Left) / Math.Max(1.0, _roomCardRect.Width);
                _state = RoamState.Hidden;
                _bodyAngleDeg = 0;
                _manualForceOut = false;
                _actor.Clip = null;
                _actor.InvalidateVisual();
                if (ReturnedHomeAt != null) ReturnedHomeAt(normX);
                else if (ReturnedHome != null) ReturnedHome();
                return;
            }

            // 2. Dropped right inside Visualizer widget when interaction is ON -> ride waves / spin ring / bubble orbit / bounce bars!
            if (_settings.PetInteractVisualizer)
            {
                for (int i = 0; i < platforms.Count; i++)
                {
                    RoamPlatform p = platforms[i];
                    if (p.Kind == WidgetKind.Visualizer && p.VisWidget != null && p.Bounds.Contains(dropPt.X, dropPt.Y))
                    {
                        EnterVisualizerMode(p);
                        return;
                    }
                }
            }

            // 2b. Dropped onto or just above Music progress bar line -> sit right on it!
            for (int i = 0; i < platforms.Count; i++)
            {
                RoamPlatform p = platforms[i];
                if (p.IsSubLedge && dropPt.X >= p.Bounds.Left - 8 && dropPt.X <= p.Bounds.Right + 8 && Math.Abs(dropPt.Y - p.Bounds.Top) <= 30)
                {
                    _x = Math.Max(p.Bounds.Left + 14, Math.Min(p.Bounds.Right - 14, dropPt.X));
                    LandOnPlatform(p);
                    return;
                }
            }

            // 2c. Animals dropped directly on Music/Pomodoro/Stopwatch/Weather/Calendar may play with Play button or nibble!
            PetSpecies dropSp = (_settings.Pet != null) ? _settings.Pet.GetSpecies() : PetSpecies.Cat;
            if (dropSp != PetSpecies.Bird)
            {
                for (int i = 0; i < platforms.Count; i++)
                {
                    RoamPlatform p = platforms[i];
                    if (!p.IsPetRoom && !p.IsScreenFloor && !p.IsSubLedge && p.Kind != WidgetKind.Visualizer && p.Bounds.Contains(dropPt.X, dropPt.Y))
                    {
                        if (p.Kind == WidgetKind.Music && TryStartPlayButtonHeadbutt()) return;
                        if (TryStartNibble(p.Kind)) return;
                    }
                }
            }

            // 3. Dropped near a vertical left/right wall of a bordered widget -> latch on and climb!
            for (int i = 0; i < platforms.Count; i++)
            {
                RoamPlatform p = platforms[i];
                if (dropPt.Y >= p.Bounds.Top + 18 && dropPt.Y <= p.Bounds.Bottom - 10)
                {
                    if (Math.Abs(dropPt.X - p.Bounds.Left) < 20)
                    {
                        StartWallClimb(p, -1, dropPt.Y);
                        return;
                    }
                    if (Math.Abs(dropPt.X - p.Bounds.Right) < 20)
                    {
                        StartWallClimb(p, 1, dropPt.Y);
                        return;
                    }
                }
            }

            // 4. Otherwise fall smoothly under gravity onto next bordered widget top or screen floor!
            _state = RoamState.Falling;
            _bodyAngleDeg = 0;
            _vx = Math.Max(-180, Math.Min(180, _dragVelX * 0.25));
            _vy = 0;
        }

        private void StartWallClimb(RoamPlatform p, int side, double startY)
        {
            _currentPlatform = p;
            _climbSide = side;
            // Feet touch the vertical wall & head points UP!
            // side = -1 (left wall): wall is on pet's RIGHT (+X) -> facingRight = true, angle = -90° (head -> UP, feet -> RIGHT)
            // side = +1 (right wall): wall is on pet's LEFT (-X) -> facingRight = false, angle = +90° (head -> UP, feet -> LEFT)
            _x = (side < 0) ? (p.Bounds.Left - 1) : (p.Bounds.Right + 1);
            _y = Math.Max(p.Bounds.Top + 12, Math.Min(p.Bounds.Bottom - 8, startY));
            _vx = 0;
            _vy = 0;
            _facingRight = (side < 0);
            _bodyAngleDeg = (side < 0) ? -90 : 90;
            _state = RoamState.ClimbingWall;
            _stateTimer = 8.0;
        }

        private void EnterVisualizerMode(RoamPlatform visPlat)
        {
            if (visPlat == null || visPlat.VisWidget == null) return;
            VisualizerStyle style;
            float[] bands;
            float level;
            double phase;
            bool mirror;
            visPlat.VisWidget.GetPetSurfaceSnapshot(out style, out bands, out level, out phase, out mirror);
            _currentPlatform = visPlat;
            _vy = 0;
            _vx = 0;
            _stateTimer = 14.0 + _rng.NextDouble() * 8.0;

            if (style == VisualizerStyle.CircularWave)
            {
                _state = RoamState.VisBubbleOrbit;
                _centerSpinMode = true;
                _wheelAngleRad = 0;
                _wheelDir = (_rng.NextDouble() < 0.5 ? -1 : 1);
                _x = visPlat.Bounds.Left + visPlat.Bounds.Width * 0.5;
                _y = visPlat.Bounds.Top + visPlat.Bounds.Height * 0.5;
                _prevVisSurfaceY = _y;
            }
            else if (style == VisualizerStyle.RadialRing || style == VisualizerStyle.DoubleHalo)
            {
                _centerSpinMode = false;
                _state = RoamState.VisWheelRunning;
                _wheelAngleRad = Math.PI * 0.5;
                _wheelRunPhase = 0;
                _wheelDir = (_rng.NextDouble() < 0.5 ? -1 : 1);
                _facingRight = (_wheelDir > 0);
                _prevVisSurfaceY = _y;
            }
            else if (style == VisualizerStyle.Bars || style == VisualizerStyle.LedSegments)
            {
                _centerSpinMode = false;
                _state = RoamState.VisBarRiding;
                _x = Math.Max(visPlat.Bounds.Left + 28, Math.Min(visPlat.Bounds.Right - 28, _x));
                _prevVisSurfaceY = SampleBarTopYAt(visPlat, bands, mirror, _x);
                _y = _prevVisSurfaceY;
            }
            else
            {
                _centerSpinMode = false;
                _state = RoamState.VisWaveSurfing;
                _x = Math.Max(visPlat.Bounds.Left + 28, Math.Min(visPlat.Bounds.Right - 28, _x));
                _prevVisSurfaceY = SampleWaveY(visPlat, style, bands, phase, _x);
                _y = _prevVisSurfaceY;
            }
        }

        private static double SampleBarTopY(RoamPlatform p, float[] bands, bool mirror)
        {
            double padX = 20, padY = 22;
            double drawW = Math.Max(10, p.Bounds.Width - padX * 2);
            double drawH = Math.Max(10, p.Bounds.Height - padY * 2);
            if (bands == null || bands.Length == 0) return p.Bounds.Bottom - padY;
            return p.Bounds.Bottom - padY - 10;
        }

        private double SampleBarTopYAt(RoamPlatform p, float[] bands, bool mirror, double worldX)
        {
            double padX = 20, padY = 22;
            double drawW = Math.Max(10, p.Bounds.Width - padX * 2);
            double drawH = Math.Max(10, p.Bounds.Height - padY * 2);
            double baseY = mirror ? (p.Bounds.Top + p.Bounds.Height * 0.5) : (p.Bounds.Bottom - padY);
            double maxH = mirror ? (drawH * 0.48) : drawH;
            if (bands == null || bands.Length == 0) return baseY - 10;
            double norm = Math.Max(0.0, Math.Min(0.999, (worldX - (p.Bounds.Left + padX)) / drawW));
            int idx = (int)(norm * bands.Length);
            double v = Math.Max(0.03, bands[Math.Max(0, Math.Min(bands.Length - 1, idx))]);
            return baseY - v * maxH;
        }

        private static double SampleWaveY(RoamPlatform p, VisualizerStyle style, float[] bands, double phase, double worldX)
        {
            double padX = 20, padY = 22;
            double drawW = Math.Max(10, p.Bounds.Width - padX * 2);
            double drawH = Math.Max(10, p.Bounds.Height - padY * 2);
            double h = p.Bounds.Height;
            double midY = p.Bounds.Top + h * 0.5;
            if (bands == null || bands.Length == 0) return midY;
            double norm = Math.Max(0.0, Math.Min(1.0, (worldX - (p.Bounds.Left + padX)) / drawW));
            int n = bands.Length;
            int idx = Math.Max(0, Math.Min(n - 1, (int)(norm * (n - 1))));
            double v = Math.Max(0.04, bands[idx]);

            if (style == VisualizerStyle.HorizonLine || style == VisualizerStyle.MinimalLine)
            {
                double env = Math.Sin(Math.PI * norm);
                double offset = v * drawH * 0.45 * env * Math.Sin(idx * 0.85 + phase * 1.9);
                return midY - offset;
            }
            if (style == VisualizerStyle.Ribbon)
            {
                return (p.Bounds.Bottom - padY) - v * drawH * 0.82;
            }
            if (style == VisualizerStyle.MirroredWave)
            {
                double half = n / 2.0;
                int bi = (int)Math.Min(n - 1, Math.Abs(idx - half) / Math.Max(1.0, half) * (n - 1));
                double bv = Math.Max(0.04, bands[bi]);
                return midY - bv * drawH * 0.48;
            }
            // SoftDots, TwinScope, Constellation
            return (p.Bounds.Bottom - padY) - v * drawH * 0.72;
        }

        public void Tick(double dt, List<RoamPlatform> platforms)
        {
            if (_state == RoamState.Hidden || _settings.Pet == null) return;

            double ow = Math.Max(200, ActualWidth);
            double oh = Math.Max(200, ActualHeight);
            PetSpecies sp = _settings.Pet.GetSpecies();
            _scale = Math.Max(0.74, Math.Min(1.06, ow / 1650.0 * 0.98));

            _roomCardRect = Rect.Empty;
            for (int i = 0; i < platforms.Count; i++)
                if (platforms[i].IsPetRoom) { _roomCardRect = platforms[i].Bounds; break; }

            _animTime += dt;
            if (_pbCooldown > 0) _pbCooldown -= dt;
            StepPlayBall(dt, ow, oh);
            _blinkTimer -= dt;
            if (_blinkTimer <= 0) { _isBlinking = !_isBlinking; _blinkTimer = _isBlinking ? 0.13 : (2.4 + _rng.NextDouble() * 3.8); }
            _earTimer -= dt;
            if (_earTimer <= 0) { _earTwitch = 1.0; _earTimer = 3.8 + _rng.NextDouble() * 5.2; } else _earTwitch = 0;
            if (_landingSquash > 0.005) _landingSquash *= 0.82; else _landingSquash = 0;

            if (_audio != null && _settings.PetReactToMusic)
            {
                float lvl, bass;
                _audio.SampleLevelAndBass(out lvl, out bass);
                _audioLevel = lvl;
                _smoothBass = _smoothBass * 0.72f + bass * 0.28f;
                if (bass - _prevBass > 0.16f && bass > 0.22f) _beatPulse = Math.Min(1.2, _beatPulse + 0.65);
                _prevBass = bass;
            }
            else { _audioLevel = 0; _smoothBass *= 0.85f; }
            if (_beatPulse > 0.01) _beatPulse *= 0.86; else _beatPulse = 0;
            double tgtMusic = (_settings.PetReactToMusic && (_musicPlaying || _audioLevel > 0.08f)) ? 1.0 : 0.0;
            _musicEnergy += (tgtMusic - _musicEnergy) * 0.08;

            // Validate platform for standing/walking/sleeping/climbing/visualizer states — border OFF = immediate fall!
            if (_currentPlatform != null && !_currentPlatform.IsScreenFloor &&
                _state != RoamState.Dragging && _state != RoamState.Jumping && _state != RoamState.Emerging && _state != RoamState.Returning)
            {
                bool isVisState = (_state == RoamState.VisWheelRunning || _state == RoamState.VisBubbleOrbit || _state == RoamState.VisBarRiding || _state == RoamState.VisWaveSurfing);
                RoamPlatform stillThere = null;
                for (int i = 0; i < platforms.Count; i++)
                {
                    RoamPlatform p = platforms[i];
                    if (_state == RoamState.ClimbingWall && p.Kind == _currentPlatform.Kind && Math.Abs(p.Bounds.Left - _currentPlatform.Bounds.Left) < 20)
                    { stillThere = p; break; }
                    if (isVisState && p.Kind == WidgetKind.Visualizer && p.VisWidget != null)
                    { stillThere = p; break; }
                    if (!isVisState && _state != RoamState.ClimbingWall && _state != RoamState.NibblingUI && _state != RoamState.ApproachingNibble && _state != RoamState.HeadbuttingPlay && _x >= p.Bounds.Left - 8 && _x <= p.Bounds.Right + 8 && Math.Abs(p.Bounds.Top - _y) < 14)
                    { stillThere = p; break; }
                }
                if (_state == RoamState.NibblingUI || _state == RoamState.ApproachingNibble || _state == RoamState.HeadbuttingPlay)
                {
                    stillThere = _currentPlatform;
                }
                if (stillThere == null || (isVisState && !_settings.PetInteractVisualizer))
                {
                    _currentPlatform = null;
                    _bodyAngleDeg = 0;
                    _centerSpinMode = false;
                    _state = RoamState.Falling;
                    _vy = 0;
                    _vx *= 0.3;
                }
                else
                {
                    _currentPlatform = stillThere;
                    if (!isVisState && _state != RoamState.ClimbingWall) _y = stillThere.Bounds.Top;
                }
            }

            if (_state == RoamState.Emerging)
            {
                double exitSpeed = (sp == PetSpecies.Bird) ? 145 : 108;
                _x += exitSpeed * dt;
                _facingRight = true;
                _bodyAngleDeg = 0;
                double emergeEdge = _roomCardRect.IsEmpty ? (_x + 1) : _roomCardRect.Right;
                if (_x >= emergeEdge + 38)
                {
                    _actor.Clip = null;
                    if (sp == PetSpecies.Bird)
                    {
                        _state = RoamState.BirdSoaring;
                        _flyTargetX = Math.Min(ow - 120, _x + 260);
                        _flyTargetY = Math.Max(90, _y - 180);
                        _vx = 135;
                        _vy = -70;
                        _stateTimer = 5.0;
                    }
                    else
                    {
                        _state = RoamState.Falling;
                        _vx = 80;
                        _vy = -240;
                    }
                }
            }
            else if (_state == RoamState.Returning)
            {
                if (_roomCardRect.IsEmpty) { ForceReturnHome(); return; }
                double entryX = _roomCardRect.Right + 26;
                double entryY = _roomCardRect.Top + _roomCardRect.Height * 0.71;
                _bodyAngleDeg = 0;
                _centerSpinMode = false;
                if (!_returningThroughDoor)
                {
                    double dx = entryX - _x, dy = entryY - _y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist > 16)
                    {
                        double spd = (sp == PetSpecies.Bird) ? 230 : 165;
                        _x += (dx / dist) * spd * dt;
                        _y += (dy / dist) * spd * dt;
                        _facingRight = dx > 0;
                    }
                    else
                    {
                        _y = entryY;
                        _returningThroughDoor = true;
                        _facingRight = false;
                    }
                }
                else
                {
                    // Latch straight inward through the doorway — never flips back toward entryX!
                    _y += (entryY - _y) * Math.Min(1.0, dt * 10.0);
                    _x -= (sp == PetSpecies.Bird ? 145 : 125) * dt;
                    _facingRight = false;
                    if (_x < _roomCardRect.Right - 14) { ForceReturnHome(); return; }
                }
            }
            else if (_state == RoamState.ClimbingWall && _currentPlatform != null)
            {
                // Scramble smoothly up vertical side edge of widget card (paws touching wall, head UP!)
                _x = (_climbSide < 0) ? (_currentPlatform.Bounds.Left - 1) : (_currentPlatform.Bounds.Right + 1);
                _facingRight = (_climbSide < 0);
                _bodyAngleDeg = (_climbSide < 0) ? -90 : 90;
                _y -= 68.0 * dt;
                if (_y <= _currentPlatform.Bounds.Top + 4)
                {
                    // Mantle right onto top edge!
                    _y = _currentPlatform.Bounds.Top;
                    _x = (_climbSide < 0) ? (_currentPlatform.Bounds.Left + 26) : (_currentPlatform.Bounds.Right - 26);
                    _bodyAngleDeg = 0;
                    _facingRight = (_climbSide < 0);
                    _landingSquash = 0.65;
                    _state = RoamState.Standing;
                    _stateTimer = 2.8 + _rng.NextDouble() * 2.5;
                    SpawnBurst("dust", _x, _y, 3);
                }
            }
            else if (_state == RoamState.VisWheelRunning && _currentPlatform != null && _currentPlatform.VisWidget != null)
            {
                // Calm slow-to-medium wheel crawl spinning the ring faster (continuous phase integration = zero jitter!)
                VisualizerStyle style; float[] bands; float level; double phase; bool mirror;
                _currentPlatform.VisWidget.GetPetSurfaceSnapshot(out style, out bands, out level, out phase, out mirror);
                if (style != VisualizerStyle.RadialRing && style != VisualizerStyle.DoubleHalo)
                {
                    EnterVisualizerMode(_currentPlatform);
                }
                else
                {
                    double drawW = Math.Max(10, _currentPlatform.Bounds.Width - 40);
                    double drawH = Math.Max(10, _currentPlatform.Bounds.Height - 44);
                    double minD = Math.Min(drawW, drawH);
                    double cx = _currentPlatform.Bounds.Left + _currentPlatform.Bounds.Width * 0.5;
                    double cy = _currentPlatform.Bounds.Top + _currentPlatform.Bounds.Height * 0.5;
                    double baseR = (style == VisualizerStyle.DoubleHalo) ? (minD * 0.17 + level * minD * 0.04) : (minD * 0.25 + level * minD * 0.04);
                    double wheelR = Math.Max(20, baseR - 5);

                    // Continuous smooth crawl phase (no teleporting!)
                    double crawlRate = 1.6 + level * 2.4;
                    _wheelRunPhase += dt * crawlRate;
                    double swayRad = Math.Sin(_wheelRunPhase) * 0.14;
                    double targetAngle = Math.PI * 0.5 + swayRad;
                    _wheelAngleRad += (targetAngle - _wheelAngleRad) * 0.22;

                    _x = cx + Math.Cos(_wheelAngleRad) * wheelR;
                    _y = cy + Math.Sin(_wheelAngleRad) * wheelR + 4;
                    _facingRight = (_wheelDir > 0);
                    double targetDeg = (_wheelDir > 0 ? -9.0 : 9.0) + swayRad * 34.0;
                    _bodyAngleDeg += (targetDeg - _bodyAngleDeg) * 0.18;

                    // Actually spin the Visualizer ring faster as the pet runs!
                    _currentPlatform.VisWidget.AddPetSpinBoost(_wheelDir * (0.012 + level * 0.030));

                    if (level > 0.35 && _rng.NextDouble() < 0.025) SpawnBurst("note", _x, _y - 34, 1);
                    _stateTimer -= dt;
                    if (_stateTimer <= 0)
                    {
                        _bodyAngleDeg = 0;
                        _state = RoamState.Falling;
                        _vy = -250;
                        _vx = _wheelDir * 95;
                    }
                }
            }
            else if (_state == RoamState.VisBubbleOrbit && _currentPlatform != null && _currentPlatform.VisWidget != null)
            {
                // Stay right in the CENTER of the CircularWave bubble and spin smoothly in place!
                VisualizerStyle style; float[] bands; float level; double phase; bool mirror;
                _currentPlatform.VisWidget.GetPetSurfaceSnapshot(out style, out bands, out level, out phase, out mirror);
                if (style != VisualizerStyle.CircularWave)
                {
                    _centerSpinMode = false;
                    EnterVisualizerMode(_currentPlatform);
                }
                else
                {
                    double cx = _currentPlatform.Bounds.Left + _currentPlatform.Bounds.Width * 0.5;
                    double cy = _currentPlatform.Bounds.Top + _currentPlatform.Bounds.Height * 0.5;
                    _centerSpinMode = true;
                    _x += (cx - _x) * Math.Min(1.0, dt * 10.0);
                    _y += (cy - _y) * Math.Min(1.0, dt * 10.0);
                    _facingRight = (_wheelDir > 0);
                    double spinDegPerSec = (115.0 + level * 155.0) * _wheelDir;
                    _wheelAngleRad += (spinDegPerSec * Math.PI / 180.0) * dt;
                    _bodyAngleDeg = _wheelAngleRad * 57.2957795;
                    _currentPlatform.VisWidget.AddPetSpinBoost(_wheelDir * (0.010 + level * 0.024));

                    if (level > 0.3 && _rng.NextDouble() < 0.02) SpawnBurst("spark", _x, _y, 1);
                    _stateTimer -= dt;
                    if (_stateTimer <= 0)
                    {
                        _bodyAngleDeg = 0;
                        _centerSpinMode = false;
                        _state = RoamState.Falling;
                        _vy = -240;
                        _vx = _wheelDir * 90;
                    }
                }
            }
            else if (_state == RoamState.BirdSoaring)
            {
                // Silky smooth velocity-steered flying & soaring glide for Bird!
                double dx = _flyTargetX - _x;
                double dy = _flyTargetY - _y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 24)
                {
                    if (_jumpTarget != null && !_jumpTarget.IsScreenFloor)
                    {
                        LandOnPlatform(_jumpTarget);
                        _rig.BirdGliding = false;
                        _rig.BirdPitchDeg = 0;
                    }
                    else
                    {
                        _state = RoamState.BirdSoaring;
                        _flyTargetX = 90 + _rng.NextDouble() * Math.Max(120, ow - 180);
                        _flyTargetY = 80 + _rng.NextDouble() * Math.Max(120, oh - 220);
                        _jumpTarget = null;
                        _stateTimer -= 1.0;
                        if (_stateTimer <= 0)
                        {
                            if (platforms.Count > 0)
                            {
                                RoamPlatform dest = platforms[_rng.Next(platforms.Count)];
                                _jumpTarget = dest;
                                _flyTargetX = dest.Bounds.Left + 34 + _rng.NextDouble() * Math.Max(10, dest.Bounds.Width - 68);
                                _flyTargetY = dest.Bounds.Top;
                            }
                            _stateTimer = 4.5 + _rng.NextDouble() * 4.0;
                        }
                    }
                }
                else
                {
                    double cruise = 155.0;
                    double desVx = (dx / dist) * cruise;
                    double desVy = (dy / dist) * cruise;
                    _vx += (desVx - _vx) * Math.Min(1.0, dt * 3.4);
                    _vy += (desVy - _vy) * Math.Min(1.0, dt * 3.4);
                    _glideCycle += dt;
                    double liftWave = Math.Sin(_glideCycle * 2.2) * 18.0;
                    _x += _vx * dt;
                    _y += (_vy + liftWave) * dt;
                    _x = Math.Max(30, Math.Min(ow - 30, _x));
                    _y = Math.Max(38, Math.Min(oh - 36, _y));
                    if (Math.Abs(_vx) > 8) _facingRight = _vx > 0;
                    // Glide smoothly when descending or mid-cruise; flap steadily when climbing!
                    _rig.BirdGliding = (_vy > 10 || (Math.Sin(_glideCycle * 1.8) > 0.25 && _vy > -22));
                    double targetPitch = Math.Max(-18, Math.Min(14, Math.Atan2(_vy, Math.Max(45, Math.Abs(_vx))) * 57.3));
                    _rig.BirdPitchDeg += (targetPitch - _rig.BirdPitchDeg) * 0.14;
                }
                _bodyAngleDeg = 0;
            }
            else if (_state == RoamState.ApproachingNibble)
            {
                // Smooth hop/arc straight onto the UI target instead of teleporting!
                _bodyAngleDeg = 0;
                _nibbleApproachT += dt / 0.28;
                double t = Math.Min(1.0, _nibbleApproachT);
                double ease = 1.0 - (1.0 - t) * (1.0 - t);
                double arcLift = Math.Sin(t * Math.PI) * 34.0;
                _x = _nibbleStartX + (_nibbleTargetX - _nibbleStartX) * ease;
                _y = _nibbleStartY + (_nibbleTargetY - _nibbleStartY) * ease - arcLift;
                _facingRight = (_nibbleTargetX >= _nibbleStartX);
                if (t >= 1.0)
                {
                    _x = _nibbleTargetX;
                    _y = _nibbleTargetY;
                    _state = RoamState.NibblingUI;
                    _stateTimer = 1.35;
                    SpawnBurst("spark", _x, _y - 12, 4);
                }
            }
            else if (_state == RoamState.HeadbuttingPlay)
            {
                // Anticipate -> lunge forward with headbutt -> pop the Play/Pause button out as a real bouncing ball!
                _headbuttTimer += dt;
                double t = Math.Min(1.0, _headbuttTimer / 0.42);
                if (t < 0.45)
                {
                    // Gentle crouch/pull back anticipation
                    _bodyAngleDeg = _facingRight ? -10 : 10;
                    _x += (_headbuttTarget.X + (_facingRight ? -38 : 38) - _x) * Math.Min(1.0, dt * 10.0);
                    _y += (_headbuttTarget.Y + 14 - _y) * Math.Min(1.0, dt * 10.0);
                }
                else
                {
                    // Fast headbutt lunge into button!
                    _bodyAngleDeg = _facingRight ? 22 : -22;
                    _x += (_headbuttTarget.X + (_facingRight ? -14 : 14) - _x) * Math.Min(1.0, dt * 20.0);
                    _y += (_headbuttTarget.Y + 12 - _y) * Math.Min(1.0, dt * 16.0);
                    if (!_headbuttStruck && t >= 0.62)
                    {
                        _headbuttStruck = true;
                        LaunchPoppedPlayButton(ow, oh);
                    }
                }
                if (_headbuttTimer >= 0.56)
                {
                    _bodyAngleDeg = 0;
                    _state = RoamState.Falling;
                    _vy = -120;
                    _vx = _facingRight ? -40 : 40;
                    _currentPlatform = null;
                }
            }
            else if (_state == RoamState.NibblingUI)
            {
                _bodyAngleDeg = 0;
                _stateTimer -= dt;
                if (_rng.NextDouble() < 0.08) SpawnBurst("spark", _x + (_facingRight ? 18 : -18), _y - 10, 1);
                if (_stateTimer <= 0)
                {
                    _state = RoamState.Falling;
                    _vy = -140;
                    _currentPlatform = null;
                }
            }
            else if (_state == RoamState.VisBarRiding && _currentPlatform != null && _currentPlatform.VisWidget != null)
            {
                // Bounce up when bars shoot upward, glide/float down slowly as bars fall!
                VisualizerStyle style; float[] bands; float level; double phase; bool mirror;
                _currentPlatform.VisWidget.GetPetSurfaceSnapshot(out style, out bands, out level, out phase, out mirror);
                if (style != VisualizerStyle.Bars && style != VisualizerStyle.LedSegments)
                {
                    EnterVisualizerMode(_currentPlatform);
                }
                else
                {
                    double drift = Math.Sin(_animTime * 0.7) * 52.0;
                    _x = Math.Max(_currentPlatform.Bounds.Left + 26, Math.Min(_currentPlatform.Bounds.Right - 26, _x + drift * dt));
                    _facingRight = drift >= 0;
                    double barTopY = SampleBarTopYAt(_currentPlatform, bands, mirror, _x);
                    double barRiseSpeed = (_prevVisSurfaceY - barTopY) / Math.Max(0.01, dt);
                    _prevVisSurfaceY = barTopY;

                    if (_y >= barTopY - 2)
                    {
                        _y = barTopY;
                        if (barRiseSpeed > 95)
                        {
                            // Sudden rising bar launches pet playfully into a soft bounce!
                            _vy = -Math.Max(140, Math.Min(340, barRiseSpeed * 0.85));
                            _landingSquash = 0.55;
                            SpawnBurst("spark", _x, _y, 2);
                        }
                        else _vy = 0;
                    }
                    else
                    {
                        // Soft airy floating descent down toward descending bar!
                        _vy += 260.0 * dt;
                        _y += _vy * dt;
                        if (_y >= barTopY) { _y = barTopY; _vy = 0; _landingSquash = 0.4; }
                    }
                    _bodyAngleDeg = Math.Max(-14, Math.Min(14, _vy * 0.04));
                    _stateTimer -= dt;
                    if (_stateTimer <= 0) { _bodyAngleDeg = 0; _state = RoamState.Falling; _vy = -240; }
                }
            }
            else if (_state == RoamState.VisWaveSurfing && _currentPlatform != null && _currentPlatform.VisWidget != null)
            {
                // Surf smoothly along live wave/ribbon/dot curve tilting with exact wave slope!
                VisualizerStyle style; float[] bands; float level; double phase; bool mirror;
                _currentPlatform.VisWidget.GetPetSurfaceSnapshot(out style, out bands, out level, out phase, out mirror);
                if (style == VisualizerStyle.RadialRing || style == VisualizerStyle.DoubleHalo || style == VisualizerStyle.CircularWave ||
                    style == VisualizerStyle.Bars || style == VisualizerStyle.LedSegments)
                {
                    EnterVisualizerMode(_currentPlatform);
                }
                else
                {
                    double surfSpd = Math.Sin(_animTime * 0.85) * 62.0;
                    _x = Math.Max(_currentPlatform.Bounds.Left + 26, Math.Min(_currentPlatform.Bounds.Right - 26, _x + surfSpd * dt));
                    _facingRight = surfSpd >= 0;
                    double targetY = SampleWaveY(_currentPlatform, style, bands, phase, _x);
                    double rightY = SampleWaveY(_currentPlatform, style, bands, phase, _x + 14);
                    double slopeDeg = Math.Atan2(rightY - targetY, 14.0) * 57.3;
                    _bodyAngleDeg += (Math.Max(-26, Math.Min(26, slopeDeg)) - _bodyAngleDeg) * 0.18;
                    double diffY = targetY - _y;
                    // Quick rise with peaks, gentler float down troughs!
                    _y += diffY * (diffY < 0 ? 0.34 : 0.14);
                    _stateTimer -= dt;
                    if (_stateTimer <= 0) { _bodyAngleDeg = 0; _state = RoamState.Falling; _vy = -220; }
                }
            }
            else if (_state == RoamState.Jumping || _state == RoamState.Falling)
            {
                double prevY = _y;
                double gravity = (sp == PetSpecies.Bird) ? 220.0 : 980.0;
                _bodyAngleDeg = 0;
                if (sp == PetSpecies.Bird && _state == RoamState.Jumping && _jumpTarget != null)
                {
                    double tx = Math.Max(_jumpTarget.Bounds.Left + 28, Math.Min(_jumpTarget.Bounds.Right - 28, _targetX));
                    double dx = tx - _x, dy = _jumpTarget.Bounds.Top - _y;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    _facingRight = dx >= 0;
                    if (d < 16) LandOnPlatform(_jumpTarget);
                    else { _x += (dx / d) * 235 * dt; _y += (dy / d) * 235 * dt + Math.Sin(_animTime * 9.0) * 1.4; }
                }
                else
                {
                    _vy += gravity * dt;
                    _x += _vx * dt;
                    _y += _vy * dt;
                    if (_x < 24) { _x = 24; _vx = Math.Abs(_vx) * 0.4; _facingRight = true; }
                    if (_x > ow - 24) { _x = ow - 24; _vx = -Math.Abs(_vx) * 0.4; _facingRight = false; }

                    if (_vy >= 0)
                    {
                        RoamPlatform landed = null;
                        double bestY = double.MaxValue;
                        for (int i = 0; i < platforms.Count; i++)
                        {
                            RoamPlatform p = platforms[i];
                            double pTop = p.Bounds.Top;
                            if (_x >= p.Bounds.Left + 6 && _x <= p.Bounds.Right - 6 && prevY <= pTop + 10 && _y >= pTop)
                                if (pTop < bestY) { bestY = pTop; landed = p; }
                        }
                        if (landed != null) LandOnPlatform(landed);
                        else if (_y >= oh - 4)
                        {
                            _y = oh - 4; _vy = 0; _vx = 0;
                            _currentPlatform = MakeFloorPlatform(ow, oh);
                            _state = RoamState.Standing;
                            _stateTimer = 2.6 + _rng.NextDouble() * 2.2;
                            _landingSquash = 0.85;
                            SpawnBurst("dust", _x, _y, 4);
                        }
                    }
                }
            }
            else if (_state == RoamState.Walking)
            {
                double diff = _targetX - _x;
                double spd = (sp == PetSpecies.GuineaPig) ? 62 : (sp == PetSpecies.Bird ? 56 : 92);
                _bodyAngleDeg = 0;
                if (Math.Abs(diff) > 6) { _x += Math.Sign(diff) * Math.Min(Math.Abs(diff), spd * dt); _facingRight = diff > 0; }
                else { _state = RoamState.Standing; _stateTimer = 2.4 + _rng.NextDouble() * 3.0; MaybeInteractWithCurrentWidget(); }
            }
            else if (_state != RoamState.Dragging)
            {
                _bodyAngleDeg = 0;
                _stateTimer -= dt;
                if (_state == RoamState.Sleeping && _rng.NextDouble() < 0.025)
                    SpawnBurst("z", _x + (_facingRight ? 18 : -18), _y - 42, 1);
                if (_musicEnergy > 0.25 && _state != RoamState.Sleeping && _rng.NextDouble() < 0.02)
                    SpawnBurst("note", _x + 12, _y - 46, 1);
                if (_stateTimer <= 0)
                    PickNextFreeRoamAction(platforms, ow, oh, sp);
            }

            double velX = (_x - _prevX) / Math.Max(0.01, dt);
            _prevX = _x;
            double tilt = (_state == RoamState.Curious) ? ((_lastCursorX >= _x ? 1 : -1) * 9.0)
                : (_musicEnergy > 0.25 && _state != RoamState.Sleeping ? Math.Sin(_animTime * 4.5) * 6.0 * (0.4 + _smoothBass) : 0);
            _rig.LookX = Math.Max(-1, Math.Min(1, (_lastCursorX - _x) / 140.0));
            _rig.LookY = Math.Max(-1, Math.Min(1, (_lastCursorY - _y) / 120.0));
            _rig.StepSecondaryPhysics(dt, sp, MapPose(), _facingRight, _scale, velX, _vy, _animTime, _musicEnergy, _smoothBass, tilt, _earTwitch);

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                OverlayParticle pt = _particles[i];
                pt.Life += dt;
                if (pt.Life >= pt.MaxLife) { _particles.RemoveAt(i); continue; }
                pt.X += pt.Vx * dt; pt.Y += pt.Vy * dt;
            }

            UpdateActorBounds();
            _actor.InvalidateVisual();
        }

        private void LandOnPlatform(RoamPlatform p)
        {
            _y = p.Bounds.Top; _vy = 0; _vx = 0;
            _bodyAngleDeg = 0;
            _rig.BirdGliding = false;
            _rig.BirdPitchDeg = 0;
            _currentPlatform = p; _jumpTarget = null;
            _state = RoamState.Standing;
            _stateTimer = 2.6 + _rng.NextDouble() * 3.0;
            _landingSquash = 0.85;
            SpawnBurst("dust", _x, _y, 4);
            MaybeInteractWithCurrentWidget();
        }

        private static RoamPlatform MakeFloorPlatform(double ow, double oh)
        {
            return new RoamPlatform { Kind = WidgetKind.Clock, Bounds = new Rect(0, oh - 4, ow, 20), IsScreenFloor = true };
        }

        private void PickNextFreeRoamAction(List<RoamPlatform> platforms, double ow, double oh, PetSpecies sp)
        {
            if (_settings.Pet != null && _settings.Pet.GateOpen && !_roomCardRect.IsEmpty && _rng.NextDouble() < 0.12)
            { CallHome(_roomCardRect); return; }

            // Smooth flying & gliding for Bird across open screen or to any widget!
            if (sp == PetSpecies.Bird)
            {
                _currentPlatform = null;
                _state = RoamState.BirdSoaring;
                _stateTimer = 4.5 + _rng.NextDouble() * 4.5;
                if (platforms.Count > 0 && _rng.NextDouble() < 0.65)
                {
                    RoamPlatform dest = platforms[_rng.Next(platforms.Count)];
                    _jumpTarget = dest;
                    _flyTargetX = dest.Bounds.Left + 34 + _rng.NextDouble() * Math.Max(10, dest.Bounds.Width - 68);
                    _flyTargetY = dest.Bounds.Top;
                }
                else
                {
                    _jumpTarget = null;
                    _flyTargetX = 90 + _rng.NextDouble() * Math.Max(120, ow - 180);
                    _flyTargetY = 80 + _rng.NextDouble() * Math.Max(120, oh - 220);
                }
                return;
            }

            // Playful Play/Pause button headbutt & bouncing ball game on Music!
            if (_currentPlatform != null && _currentPlatform.Kind == WidgetKind.Music && _rng.NextDouble() < 0.48)
            {
                if (TryStartPlayButtonHeadbutt()) return;
            }

            // Playful UI nibbling for animals only (Music LYRICS, Pomodoro/Stopwatch START, Weather, Calendar)!
            if (_currentPlatform != null && !_currentPlatform.IsPetRoom && !_currentPlatform.IsScreenFloor && !_currentPlatform.IsSubLedge && _rng.NextDouble() < 0.38)
            {
                if (TryStartNibble(_currentPlatform.Kind)) return;
            }

            // Autonomously hop INSIDE the Visualizer to ride waves / spin rings / bubble orbit / bounce bars!
            if (_settings.PetInteractVisualizer && _rng.NextDouble() < 0.28)
            {
                for (int i = 0; i < platforms.Count; i++)
                {
                    if (platforms[i].Kind == WidgetKind.Visualizer && platforms[i].VisWidget != null)
                    {
                        EnterVisualizerMode(platforms[i]);
                        return;
                    }
                }
            }

            // Autonomously climb the vertical wall of a nearby bordered widget!
            if (platforms.Count > 0 && _rng.NextDouble() < 0.24)
            {
                RoamPlatform target = platforms[_rng.Next(platforms.Count)];
                if (target.Bounds.Height >= 110)
                {
                    int side = (Math.Abs(_x - target.Bounds.Left) < Math.Abs(_x - target.Bounds.Right)) ? -1 : 1;
                    StartWallClimb(target, side, target.Bounds.Bottom - 20);
                    return;
                }
            }

            if (_musicEnergy > 0.3 && _rng.NextDouble() < 0.22)
            { _state = RoamState.MusicVibing; _stateTimer = 4.5 + _rng.NextDouble() * 3.0; return; }

            if (_settings.PetInteractStats && _cpuPercent >= 32 && _rng.NextDouble() < 0.35)
            {
                for (int i = 0; i < platforms.Count; i++)
                    if (platforms[i].Kind == WidgetKind.SystemStats) { LaunchJumpTo(platforms[i], sp); return; }
            }

            if (platforms.Count > 0 && _rng.NextDouble() < 0.48)
            {
                List<RoamPlatform> choices = new List<RoamPlatform>();
                for (int i = 0; i < platforms.Count; i++)
                    if (_currentPlatform == null || Math.Abs(platforms[i].Bounds.Top - _currentPlatform.Bounds.Top) > 12 || Math.Abs(platforms[i].Bounds.Left - _currentPlatform.Bounds.Left) > 20)
                        choices.Add(platforms[i]);
                choices.Add(MakeFloorPlatform(ow, oh));
                LaunchJumpTo(choices[_rng.Next(choices.Count)], sp);
                return;
            }

            if (_currentPlatform != null && _currentPlatform.Bounds.Width > 80 && _rng.NextDouble() < 0.58)
            {
                _targetX = _currentPlatform.Bounds.Left + 34 + _rng.NextDouble() * Math.Max(10, _currentPlatform.Bounds.Width - 68);
                _state = RoamState.Walking; _stateTimer = 5.0; return;
            }

            if (_rng.NextDouble() < 0.35) { _state = RoamState.Sleeping; _stateTimer = 7.5 + _rng.NextDouble() * 6.0; }
            else { _state = RoamState.Curious; _stateTimer = 3.0 + _rng.NextDouble() * 2.0; }
        }

        private void LaunchJumpTo(RoamPlatform dest, PetSpecies sp)
        {
            double pad = Math.Min(40, dest.Bounds.Width * 0.25);
            double tx = dest.Bounds.Left + pad + _rng.NextDouble() * Math.Max(10, dest.Bounds.Width - pad * 2);
            _targetX = tx; _jumpTarget = dest; _currentPlatform = null;
            _bodyAngleDeg = 0;
            _state = RoamState.Jumping; _facingRight = (tx >= _x);
            if (sp != PetSpecies.Bird)
            {
                double dx = tx - _x, dy = dest.Bounds.Top - _y;
                double flightT = Math.Max(0.45, Math.Min(1.05, Math.Sqrt(dx * dx + dy * dy) / 420.0));
                _vx = dx / flightT;
                _vy = (dy - 0.5 * 980.0 * flightT * flightT) / flightT;
                if (_vy > -180) _vy = -180;
            }
        }

        private bool TryStartPlayButtonHeadbutt()
        {
            if (_settings.Pet == null || _settings.Pet.GetSpecies() == PetSpecies.Bird) return false;
            if (!_settings.PetInteractMusic || _musicWidget == null || _musicCardRect.IsEmpty) return false;
            if (_playBallActive || _pbCooldown > 0) return false;
            if (_musicWidget.PetIsPlayButtonPopped) return false;

            Point relCenter;
            double diam;
            bool isPlaying;
            if (!_musicWidget.PetTryGetPlayButtonRect(out relCenter, out diam, out isPlaying)) return false;

            _headbuttTarget = new Point(_musicCardRect.Left + relCenter.X, _musicCardRect.Top + relCenter.Y);
            _pbHomeCenter = _headbuttTarget;
            _pbRadius = Math.Max(16, diam * 0.5);
            _pbIsPlaying = isPlaying;
            _facingRight = (_x <= _headbuttTarget.X);
            _headbuttTimer = 0;
            _headbuttStruck = false;
            _centerSpinMode = false;
            _state = RoamState.HeadbuttingPlay;
            return true;
        }

        private void LaunchPoppedPlayButton(double ow, double oh)
        {
            if (_musicWidget == null) return;
            Point relCenter;
            double diam;
            bool isPlaying;
            if (!_musicWidget.PetTryPopPlayButton(out relCenter, out diam, out isPlaying)) return;

            _pbHomeCenter = new Point(_musicCardRect.Left + relCenter.X, _musicCardRect.Top + relCenter.Y);
            _pbX = _pbHomeCenter.X;
            _pbY = _pbHomeCenter.Y;
            _pbRadius = Math.Max(16, diam * 0.5);
            _pbIsPlaying = isPlaying;
            double dir = _facingRight ? 1.0 : -1.0;
            _pbVx = dir * (210.0 + _rng.NextDouble() * 140.0);
            _pbVy = -260.0 - _rng.NextDouble() * 110.0;
            _pbAngle = 0;
            _pbSquash = 0.72;
            _pbLife = 0;
            _pbReturning = false;
            _pbBounds = (_musicHasBorder && !_musicCardRect.IsEmpty) ? _musicCardRect : new Rect(0, 0, ow, oh);
            _playBallActive = true;
            _playBallVisual.Visibility = Visibility.Visible;
            if (RealActionRequested != null) RealActionRequested(WidgetKind.Music);
            _pbIsPlaying = !_pbIsPlaying;
            SpawnBurst("spark", _pbX, _pbY, 6);
            UpdatePlayBallBounds();
        }

        private void StepPlayBall(double dt, double ow, double oh)
        {
            if (!_playBallActive) return;
            if (_musicWidget == null) { RestorePlayBallImmediate(); return; }

            _pbLife += dt;
            if (_pbKickCooldown > 0) _pbKickCooldown -= dt;
            if (_pbSquash > 0.005) _pbSquash *= Math.Pow(0.05, dt); else _pbSquash = 0;

            if (!_pbReturning && _pbLife >= 14.0)
                _pbReturning = true;

            if (_pbReturning)
            {
                double dx = _pbHomeCenter.X - _pbX;
                double dy = _pbHomeCenter.Y - _pbY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                _pbAngle *= 0.82;
                if (d < 8)
                {
                    RestorePlayBallImmediate();
                    _pbCooldown = 16.0;
                    return;
                }
                _pbX += dx * Math.Min(1.0, dt * 8.5);
                _pbY += dy * Math.Min(1.0, dt * 8.5);
                UpdatePlayBallBounds();
                _playBallVisual.InvalidateVisual();
                return;
            }

            // Real bouncing-ball physics with semi-implicit Euler & clean settle (never bounces endlessly!)
            Rect b = (_musicHasBorder && !_musicCardRect.IsEmpty) ? _musicCardRect : new Rect(0, 0, ow, oh);
            _pbBounds = b;
            _pbVy += 820.0 * dt;
            _pbX += _pbVx * dt;
            _pbY += _pbVy * dt;
            _pbAngle += (_pbVx / Math.Max(10.0, _pbRadius)) * dt;

            if (_pbX - _pbRadius < b.Left)
            {
                _pbX = b.Left + _pbRadius;
                _pbVx = Math.Abs(_pbVx) * 0.72;
                _pbSquash = 0.5;
            }
            else if (_pbX + _pbRadius > b.Right)
            {
                _pbX = b.Right - _pbRadius;
                _pbVx = -Math.Abs(_pbVx) * 0.72;
                _pbSquash = 0.5;
            }
            if (_pbY - _pbRadius < b.Top)
            {
                _pbY = b.Top + _pbRadius;
                _pbVy = Math.Abs(_pbVy) * 0.65;
                _pbSquash = 0.45;
            }
            else if (_pbY + _pbRadius > b.Bottom)
            {
                _pbY = b.Bottom - _pbRadius;
                if (Math.Abs(_pbVy) > 125)
                {
                    _pbSquash = Math.Min(0.80, Math.Abs(_pbVy) / 460.0);
                    _pbVy = -Math.Abs(_pbVy) * 0.60;
                    _pbVx *= 0.86;
                }
                else
                {
                    _pbVy = 0;
                    _pbVx *= Math.Pow(0.24, dt);
                    if (Math.Abs(_pbVx) < 8) _pbVx = 0;
                }
            }

            // Let pet playfully re-headbutt / bat the loose Play ball when actively moving nearby (with cooldown so it never loops endlessly!)
            if (_pbKickCooldown <= 0 && _state != RoamState.Hidden && _state != RoamState.Dragging && _state != RoamState.HeadbuttingPlay &&
                (_state == RoamState.Walking || _state == RoamState.Jumping || _state == RoamState.Falling))
            {
                double pdx = _pbX - _x;
                double pdy = _pbY - (_y - 16 * _scale);
                double pdist = Math.Sqrt(pdx * pdx + pdy * pdy);
                if (pdist < _pbRadius + 24 * _scale && _pbLife > 0.6)
                {
                    double pushDir = (pdx >= 0 ? 1.0 : -1.0);
                    _pbVx = pushDir * Math.Max(160, Math.Abs(_pbVx) * 0.75 + 110);
                    _pbVy = Math.Min(_pbVy, -195);
                    _pbSquash = 0.62;
                    _pbKickCooldown = 1.2;
                    SpawnBurst("spark", _pbX, _pbY, 3);
                }
            }

            UpdatePlayBallBounds();
            _playBallVisual.InvalidateVisual();
        }

        private void UpdatePlayBallBounds()
        {
            double box = _pbRadius * 2 + 24;
            Canvas.SetLeft(_playBallVisual, _pbX - box * 0.5);
            Canvas.SetTop(_playBallVisual, _pbY - box * 0.5);
            _playBallVisual.Width = box;
            _playBallVisual.Height = box;
        }

        private bool TryStartNibble(WidgetKind kind)
        {
            if (_settings.Pet == null || _settings.Pet.GetSpecies() == PetSpecies.Bird) return false;
            if (kind != WidgetKind.Music && kind != WidgetKind.Pomodoro && kind != WidgetKind.Stopwatch &&
                kind != WidgetKind.Weather && kind != WidgetKind.Calendar)
                return false;
            if (!IsInteractionAllowed(kind)) return false;
            if (TryNibbleCallback == null) return false;

            DateTime last;
            if (_interactCooldowns.TryGetValue(kind, out last) && (DateTime.UtcNow - last).TotalSeconds < 26.0)
                return false;

            Point? targetOverlayPt = TryNibbleCallback(kind);
            if (!targetOverlayPt.HasValue) return false;

            _interactCooldowns[kind] = DateTime.UtcNow;
            _nibbleStartX = _x;
            _nibbleStartY = _y;
            _nibbleTargetX = targetOverlayPt.Value.X;
            _nibbleTargetY = targetOverlayPt.Value.Y + 8;
            _nibbleApproachT = 0;
            _pendingNibbleKind = kind;
            _facingRight = (_nibbleTargetX >= _x);
            _bodyAngleDeg = 0;
            _centerSpinMode = false;
            _state = RoamState.ApproachingNibble;
            _stateTimer = 1.65;
            _settings.Pet.Hunger = Math.Min(100, _settings.Pet.Hunger + 8);
            _settings.Pet.Happiness = Math.Min(100, _settings.Pet.Happiness + 6);
            if (PetStatsSaved != null) PetStatsSaved();
            return true;
        }

        private bool IsInteractionAllowed(WidgetKind kind)
        {
            switch (kind)
            {
                case WidgetKind.Clock: return _settings.PetInteractClock;
                case WidgetKind.Music: return _settings.PetInteractMusic;
                case WidgetKind.Pomodoro: return _settings.PetInteractPomodoro;
                case WidgetKind.Visualizer: return _settings.PetInteractVisualizer;
                case WidgetKind.Calendar: return _settings.PetInteractCalendar;
                case WidgetKind.Weather: return _settings.PetInteractWeather;
                case WidgetKind.Stopwatch: return _settings.PetInteractStopwatch;
                case WidgetKind.SystemStats: return _settings.PetInteractStats;
                default: return false;
            }
        }

        private void MaybeInteractWithCurrentWidget()
        {
            if (_currentPlatform == null || _currentPlatform.IsScreenFloor || _currentPlatform.IsPetRoom) return;
            WidgetKind k = _currentPlatform.Kind;
            if (!IsInteractionAllowed(k)) return;
            DateTime last;
            if (_interactCooldowns.TryGetValue(k, out last) && (DateTime.UtcNow - last).TotalSeconds < 38.0) return;
            if (_rng.NextDouble() > 0.58) return;
            _interactCooldowns[k] = DateTime.UtcNow;
            if (RealActionRequested != null) RealActionRequested(k);
            SpawnBurst("spark", _x, _y - 12, 3);
        }

        private StorybookPose MapPose()
        {
            switch (_state)
            {
                case RoamState.Dragging: return StorybookPose.Dragging;
                case RoamState.Jumping:
                case RoamState.Falling:
                case RoamState.ApproachingNibble:
                case RoamState.BirdSoaring: return StorybookPose.Airborne;
                case RoamState.NibblingUI: return StorybookPose.Eating;
                case RoamState.HeadbuttingPlay: return StorybookPose.Playing;
                case RoamState.Walking:
                case RoamState.ClimbingWall:
                case RoamState.VisWheelRunning:
                case RoamState.VisBubbleOrbit:
                case RoamState.Emerging:
                case RoamState.Returning: return StorybookPose.Walking;
                case RoamState.Sleeping: return StorybookPose.Sleeping;
                case RoamState.MusicVibing:
                case RoamState.VisWaveSurfing:
                case RoamState.VisBarRiding: return StorybookPose.MusicVibing;
                case RoamState.Curious: return StorybookPose.Curious;
                default: return StorybookPose.Idle;
            }
        }

        private void UpdateActorBounds()
        {
            double boxW = 160, boxH = 140;
            Canvas.SetLeft(_actor, _x - boxW * 0.5);
            double footOffset = _centerSpinMode ? (boxH * 0.5) : (boxH - 22);
            Canvas.SetTop(_actor, _y - footOffset);
            _actor.Width = boxW; _actor.Height = boxH;

            bool clipAtDoor = (_state == RoamState.Emerging || (_state == RoamState.Returning && _returningThroughDoor));
            if (clipAtDoor && !_roomCardRect.IsEmpty)
            {
                double visibleStart = Math.Max(0, _roomCardRect.Right - Canvas.GetLeft(_actor));
                _actor.Clip = new RectangleGeometry(new Rect(visibleStart, 0, Math.Max(0, boxW - visibleStart), boxH));
            }
            else _actor.Clip = null;
        }

        private void SpawnBurst(string kind, double x, double y, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _particles.Add(new OverlayParticle
                {
                    Kind = kind,
                    X = x + (_rng.NextDouble() - 0.5) * 26,
                    Y = y + (_rng.NextDouble() - 0.5) * 14,
                    Vx = (_rng.NextDouble() - 0.5) * 32,
                    Vy = -26 - _rng.NextDouble() * 22,
                    Life = 0,
                    MaxLife = 0.9 + _rng.NextDouble() * 0.6,
                    Size = 0.85 + _rng.NextDouble() * 0.35
                });
            }
        }

        private void OnActorMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _pointerDown = true;
            _isDragging = false;
            _downPos = e.GetPosition(this);
            _lastDragPos = _downPos;
            _dragVelX = 0;
            _actor.CaptureMouse();
        }

        private void OnActorMouseMove(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            _lastCursorX = p.X; _lastCursorY = p.Y;
            if (!_pointerDown) return;
            if (Math.Abs(p.X - _downPos.X) + Math.Abs(p.Y - _downPos.Y) >= 6) _isDragging = true;
            if (_isDragging)
            {
                e.Handled = true;
                double dx = p.X - _lastDragPos.X;
                _dragVelX = dx * 8.0;
                _x = Math.Max(22, Math.Min(ActualWidth - 22, p.X));
                _y = Math.Max(46, Math.Min(ActualHeight - 4, p.Y + 18));
                if (Math.Abs(dx) > 1.2) _facingRight = dx > 0;
                _currentPlatform = null; _bodyAngleDeg = 0; _centerSpinMode = false; _returningThroughDoor = false; _state = RoamState.Dragging;
                _lastDragPos = p;
                UpdateActorBounds();
            }
        }

        private void OnActorMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pointerDown) return;
            e.Handled = true;
            bool wasDrag = _isDragging;
            _pointerDown = false; _isDragging = false;
            _actor.ReleaseMouseCapture();

            if (!wasDrag)
            {
                if (_settings.Pet != null)
                {
                    _settings.Pet.Happiness = Math.Min(100, _settings.Pet.Happiness + 8);
                    _settings.Pet.TotalPets++;
                    if (PetStatsSaved != null) PetStatsSaved();
                }
                SpawnBurst("heart", _x, _y - 42, 3);
            }
            else
            {
                HandleDropAt(e.GetPosition(this), _lastPlatformsSnapshot);
            }
        }

        private List<RoamPlatform> _lastPlatformsSnapshot = new List<RoamPlatform>();
        public void SetPlatformsSnapshot(List<RoamPlatform> platforms) { _lastPlatformsSnapshot = platforms ?? new List<RoamPlatform>(); }

        private void OnActorLostCapture(object sender, MouseEventArgs e)
        {
            if (_pointerDown || _isDragging) { _pointerDown = false; _isDragging = false; _bodyAngleDeg = 0; _state = RoamState.Falling; _vy = 0; }
        }

        private sealed class PetActorVisual : FrameworkElement
        {
            private readonly PetRoamOverlay _o;
            public PetActorVisual(PetRoamOverlay owner) { _o = owner; Cursor = Cursors.Hand; Width = 160; Height = 140; }

            protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
            {
                Point pt = hitTestParameters.HitPoint;
                Rect hitBox = _o._centerSpinMode ? new Rect(38, 30, 84, 80) : new Rect(42, 54, 76, 70);
                if (_o._state != RoamState.Hidden && hitBox.Contains(pt))
                    return new PointHitTestResult(this, pt);
                return null;
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (_o._state == RoamState.Hidden || _o._settings.Pet == null) return;
                double px = Width * 0.5;
                double py = _o._centerSpinMode ? (Height * 0.5) : (Height - 22);
                double s = _o._scale;
                ThemePalette th = _o._theme;
                PetState st = _o._settings.Pet;
                PetSpecies sp = st.GetSpecies();

                bool showShadow = (_o._state == RoamState.Standing || _o._state == RoamState.Walking || _o._state == RoamState.Sleeping || _o._state == RoamState.Curious || _o._state == RoamState.MusicVibing);
                if (showShadow && sp != PetSpecies.Bird)
                {
                    SolidColorBrush sb = new SolidColorBrush(Color.FromArgb(68, 0, 0, 0)); sb.Freeze();
                    dc.DrawEllipse(sb, null, new Point(px, py + 2), 26 * s, 5.2 * s);
                }

                double sqX = 1.0 + _o._landingSquash * 0.14 - (_o._state == RoamState.Dragging ? 0.08 : 0);
                double sqY = 1.0 - _o._landingSquash * 0.12 + (_o._state == RoamState.Dragging ? 0.11 : 0);
                double sway = _o._bodyAngleDeg + ((_o._state == RoamState.Dragging) ? Math.Sin(_o._animTime * 10.0) * 6.0 : 0);

                if (_o._centerSpinMode)
                {
                    // Rotate smoothly right around the pet's visual body center inside the bubble!
                    double bodyCenterOffY = (sp == PetSpecies.Bird ? -8.0 : -14.0) * s;
                    dc.PushTransform(new TranslateTransform(px, py));
                    dc.PushTransform(new RotateTransform(sway));
                    PetRenderer.DrawPet(
                        dc, sp, _o._rig, th, st, _o.MapPose(),
                        0, -bodyCenterOffY, s, _o._facingRight,
                        _o._animTime, _o._musicEnergy, _o._smoothBass, _o._beatPulse,
                        _o._isBlinking, sqX, sqY, 0.0, 0.35, th.Accent);
                    dc.Pop();
                    dc.Pop();
                }
                else
                {
                    PetRenderer.DrawPet(
                        dc, sp, _o._rig, th, st, _o.MapPose(),
                        px, py, s, _o._facingRight,
                        _o._animTime, _o._musicEnergy, _o._smoothBass, _o._beatPulse,
                        _o._isBlinking, sqX, sqY, sway, 0.35, th.Accent);
                }

                double left = Canvas.GetLeft(this), top = Canvas.GetTop(this);
                for (int i = 0; i < _o._particles.Count; i++)
                {
                    OverlayParticle pt = _o._particles[i];
                    double fade = 1.0 - (pt.Life / pt.MaxLife);
                    byte a = (byte)Math.Max(0, Math.Min(220, fade * 210));
                    double lx = pt.X - left, ly = pt.Y - top;
                    if (pt.Kind == "heart")
                    {
                        SolidColorBrush hb = new SolidColorBrush((th.Id == "night-red" || th.Id == "mono-ink") ? Color.FromArgb(a, th.Accent.R, th.Accent.G, th.Accent.B) : Color.FromArgb(a, 206, 128, 122));
                        hb.Freeze();
                        double r = 3.6 * pt.Size;
                        dc.DrawEllipse(hb, null, new Point(lx - r * 0.7, ly), r, r);
                        dc.DrawEllipse(hb, null, new Point(lx + r * 0.7, ly), r, r);
                        StreamGeometry tri = new StreamGeometry();
                        using (StreamGeometryContext ctx = tri.Open())
                        { ctx.BeginFigure(new Point(lx - r * 1.5, ly + r * 0.4), true, true); ctx.LineTo(new Point(lx + r * 1.5, ly + r * 0.4), true, false); ctx.LineTo(new Point(lx, ly + r * 2.2), true, false); }
                        tri.Freeze(); dc.DrawGeometry(hb, null, tri);
                    }
                    else if (pt.Kind == "z")
                    {
                        SolidColorBrush zb = new SolidColorBrush(Color.FromArgb(a, th.TextMuted.R, th.TextMuted.G, th.TextMuted.B)); zb.Freeze();
                        Pen zp = new Pen(zb, 1.4); double sz = 4.0 * pt.Size;
                        dc.DrawLine(zp, new Point(lx - sz, ly - sz), new Point(lx + sz, ly - sz));
                        dc.DrawLine(zp, new Point(lx + sz, ly - sz), new Point(lx - sz, ly + sz));
                        dc.DrawLine(zp, new Point(lx - sz, ly + sz), new Point(lx + sz, ly + sz));
                    }
                    else if (pt.Kind == "note")
                    {
                        SolidColorBrush nb = new SolidColorBrush(Color.FromArgb(a, th.Accent.R, th.Accent.G, th.Accent.B)); nb.Freeze();
                        Pen np = new Pen(nb, 1.5);
                        dc.DrawEllipse(nb, null, new Point(lx, ly), 2.8, 2.2);
                        dc.DrawLine(np, new Point(lx + 2.3, ly), new Point(lx + 2.3, ly - 9));
                        dc.DrawLine(np, new Point(lx + 2.3, ly - 9), new Point(lx + 7, ly - 7));
                    }
                    else
                    {
                        SolidColorBrush db = new SolidColorBrush(Color.FromArgb((byte)(a * 0.7), th.Accent.R, th.Accent.G, th.Accent.B)); db.Freeze();
                        dc.DrawEllipse(db, null, new Point(lx, ly), 2.8 * pt.Size, 2.8 * pt.Size);
                    }
                }
            }
        }

        private sealed class PlayBallVisual : FrameworkElement
        {
            private readonly PetRoamOverlay _o;
            public PlayBallVisual(PetRoamOverlay owner) { _o = owner; Cursor = Cursors.Hand; }

            protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
            {
                if (!_o._playBallActive) return null;
                Point c = new Point(Width * 0.5, Height * 0.5);
                double dx = hitTestParameters.HitPoint.X - c.X;
                double dy = hitTestParameters.HitPoint.Y - c.Y;
                if (dx * dx + dy * dy <= (_o._pbRadius + 4) * (_o._pbRadius + 4))
                    return new PointHitTestResult(this, hitTestParameters.HitPoint);
                return null;
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (!_o._playBallActive) return;
                double r = _o._pbRadius;
                double cx = Width * 0.5, cy = Height * 0.5;
                ThemePalette th = _o._theme;
                double sq = _o._pbSquash * 0.22;

                dc.PushTransform(new TranslateTransform(cx, cy));
                dc.PushTransform(new ScaleTransform(1.0 + sq, 1.0 - sq));
                dc.PushTransform(new RotateTransform(_o._pbAngle * 57.2957795));

                // Soft depth shadow ring + exact Music Play/Pause button styling!
                SolidColorBrush fill = new SolidColorBrush(Color.FromArgb(230, th.AccentDim.R, th.AccentDim.G, th.AccentDim.B)); fill.Freeze();
                SolidColorBrush core = new SolidColorBrush(Color.FromArgb(145, th.Surface.R, th.Surface.G, th.Surface.B)); core.Freeze();
                Pen rim = new Pen(new SolidColorBrush(Color.FromArgb(190, th.Accent.R, th.Accent.G, th.Accent.B)), 1.5); rim.Freeze();
                dc.DrawEllipse(core, null, new Point(0, 0), r, r);
                dc.DrawEllipse(fill, rim, new Point(0, 0), r, r);

                // Crisp play/pause glyph inside rotating ball
                Brush gb = new SolidColorBrush(th.Accent); gb.Freeze();
                if (_o._pbIsPlaying)
                {
                    double bw = r * 0.19, bh = r * 0.62, gap = r * 0.14;
                    dc.DrawRoundedRectangle(gb, null, new Rect(-gap - bw, -bh * 0.5, bw, bh), 1.5, 1.5);
                    dc.DrawRoundedRectangle(gb, null, new Rect(gap, -bh * 0.5, bw, bh), 1.5, 1.5);
                }
                else
                {
                    StreamGeometry tri = new StreamGeometry();
                    using (StreamGeometryContext ctx = tri.Open())
                    {
                        ctx.BeginFigure(new Point(-r * 0.24, -r * 0.34), true, true);
                        ctx.LineTo(new Point(r * 0.38, 0), true, false);
                        ctx.LineTo(new Point(-r * 0.24, r * 0.34), true, false);
                    }
                    tri.Freeze();
                    dc.DrawGeometry(gb, null, tri);
                }

                // Subtle soft matte sheen
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(55, th.TextPrimary.R, th.TextPrimary.G, th.TextPrimary.B)), null, new Point(-r * 0.30, -r * 0.32), r * 0.22, r * 0.13);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }
    }
}
