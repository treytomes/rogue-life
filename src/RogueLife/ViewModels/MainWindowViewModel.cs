using Avalonia.Media;
using Avalonia.Threading;
using RogueLife.Views;
using RogueLife.Hosting;
using Prism.Commands;
using Prism.Mvvm;
using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;

namespace RogueLife.ViewModels
{
    /// <summary>Represents MainWindowViewModel in the simulation.</summary>
    public class MainWindowViewModel : BindableBase, IDisposable
    {
        #region Constants

        private static readonly IBrush MaleBrush = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        private static readonly IBrush FemaleBrush = new SolidColorBrush(Color.FromRgb(255, 192, 203));

        #endregion

        #region Fields

        private readonly DispatcherTimer _timer;
        private readonly AppStartupSettings _startupSettings;
        private WorldCell _selectedCell;
        private Entity _selectedEntity;
        private bool _isRunning = true;
        private bool _isStepping;
        private string _timeText = "Time: 0 days, 0 hours, 0 minutes";
        private string _performanceText = "Tick: 0.0 ms  Render: 0.0 ms  Cells: 0";
        private string _runInfoText;
        private string _cellHeader = "Cell Details";
        private string _algaeText = "Algae: 0";
        private string _temperatureText = "Temperature: 0C";
        private string _humidityText = "Humidity: 0%";
        private string _entityHeader = "Entity Details";
        private string _entityName = "Name:";
        private IBrush _entityNameBrush = FemaleBrush;
        private string _entityAgeText = "Age:";
        private string _entityHungerText = "Hunger: 0%";
        private double _entityHunger;
        private string _entityThirstText = "Thirst: 0%";
        private double _entityThirst;
        private string _entityMetabolismText = "Metabolism:";
        private string _entityIsChildText = "Is child? no";
        private string _entityStateText = "State:";
        private bool _hasSelectedEntity;
        private long? _selectedEntityId;

        #endregion

        #region Constructors

        /// <summary>Creates an instance of MainWindowViewModel.</summary>
        public MainWindowViewModel(WorldSimulation simulation, AppStartupSettings startupSettings)
        {
            Simulation = simulation;
            _startupSettings = startupSettings;
            RunInfoText = FormatRunInfo();

            RunCommand = new DelegateCommand(Run, () => !IsRunning);
            PauseCommand = new DelegateCommand(Pause, () => IsRunning);
            StepCommand = new DelegateCommand(Step, () => !IsRunning);

            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(startupSettings.TickIntervalMilliseconds)
            };
            _timer.Tick += OnTimerTick;
            _timer.Start();

            RefreshDetails();
        }

        #endregion

        #region Events

        /// <summary>Defines the WorldUpdated value.</summary>
        public event EventHandler WorldUpdated;

        #endregion

        #region Properties

        internal WorldSimulation Simulation { get; private set; }

        /// <summary>Defines the SimulationReplaced value.</summary>
        public event EventHandler SimulationReplaced;

        /// <summary>Gets the RunCommand value.</summary>
        public DelegateCommand RunCommand { get; }
        /// <summary>Gets the PauseCommand value.</summary>
        public DelegateCommand PauseCommand { get; }
        /// <summary>Gets the StepCommand value.</summary>
        public DelegateCommand StepCommand { get; }

        /// <summary>Documents this simulation API member.</summary>
        public bool IsRunning
        {
            get => _isRunning;
            private set
            {
                if (SetProperty(ref _isRunning, value))
                {
                    RaiseCommandStates();
                }
            }
        }

        /// <summary>Documents this simulation API member.</summary>
        public string TimeText
        {
            get => _timeText;
            private set => SetProperty(ref _timeText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string PerformanceText
        {
            get => _performanceText;
            private set => SetProperty(ref _performanceText, value);
        }

        /// <summary>Gets the active run metadata shown beside performance information.</summary>
        public string RunInfoText
        {
            get => _runInfoText;
            private set => SetProperty(ref _runInfoText, value);
        }

        /// <summary>Gets the currently selected entity identifier for rendering.</summary>
        public long? SelectedEntityId
        {
            get => _selectedEntityId;
            private set => SetProperty(ref _selectedEntityId, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string CellHeader
        {
            get => _cellHeader;
            private set => SetProperty(ref _cellHeader, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string AlgaeText
        {
            get => _algaeText;
            private set => SetProperty(ref _algaeText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string TemperatureText
        {
            get => _temperatureText;
            private set => SetProperty(ref _temperatureText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string HumidityText
        {
            get => _humidityText;
            private set => SetProperty(ref _humidityText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public bool HasSelectedEntity
        {
            get => _hasSelectedEntity;
            private set => SetProperty(ref _hasSelectedEntity, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityHeader
        {
            get => _entityHeader;
            private set => SetProperty(ref _entityHeader, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityName
        {
            get => _entityName;
            private set => SetProperty(ref _entityName, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public IBrush EntityNameBrush
        {
            get => _entityNameBrush;
            private set => SetProperty(ref _entityNameBrush, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityAgeText
        {
            get => _entityAgeText;
            private set => SetProperty(ref _entityAgeText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityHungerText
        {
            get => _entityHungerText;
            private set => SetProperty(ref _entityHungerText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public double EntityHunger
        {
            get => _entityHunger;
            private set => SetProperty(ref _entityHunger, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityThirstText
        {
            get => _entityThirstText;
            private set => SetProperty(ref _entityThirstText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public double EntityThirst
        {
            get => _entityThirst;
            private set => SetProperty(ref _entityThirst, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityMetabolismText
        {
            get => _entityMetabolismText;
            private set => SetProperty(ref _entityMetabolismText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityIsChildText
        {
            get => _entityIsChildText;
            private set => SetProperty(ref _entityIsChildText, value);
        }

        /// <summary>Documents this simulation API member.</summary>
        public string EntityStateText
        {
            get => _entityStateText;
            private set => SetProperty(ref _entityStateText, value);
        }

        #endregion

        #region Methods

        /// <summary>Executes the UpdatePerformance behavior.</summary>
        public void UpdatePerformance(TimeSpan tickDuration, TimeSpan renderDuration, int visibleCellCount)
        {
            PerformanceText = $"Tick: {tickDuration.TotalMilliseconds:0.0} ms  Render: {renderDuration.TotalMilliseconds:0.0} ms  Cells: {visibleCellCount}";
        }

        /// <summary>Executes the SelectCell behavior.</summary>
        public void SelectCell(int x, int y)
        {
            _selectedCell = Simulation.Cells[x, y];

            _selectedEntity = Simulation.Entities.At(x, y);
            SelectedEntityId = _selectedEntity?.Id;

            RefreshDetails();
            WorldUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Executes the Dispose behavior.</summary>
        public void Dispose()
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
        }

        /// <summary>SaveSimulationAsync simulation state.</summary>
        public async Task SaveSimulationAsync(string path)
        {
            Pause();
            await SimulationStateFile.SaveAsync(path, Simulation.CaptureState("cavern"));
        }

        /// <summary>LoadSimulationAsync simulation state.</summary>
        public async Task LoadSimulationAsync(string path)
        {
            Pause();
            SimulationSaveState state = await SimulationStateFile.LoadAsync(path);
            Simulation = WorldSimulation.FromSavedState(state);
            IsRunning = false;
            _selectedCell = null;
            _selectedEntity = null;
            SelectedEntityId = null;
            TimeText = FormatTime(Simulation.WorldTime);
            RunInfoText = FormatRunInfo();
            RefreshDetails();
            SimulationReplaced?.Invoke(this, EventArgs.Empty);
            WorldUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void Run()
        {
            if (IsRunning)
            {
                return;
            }

            IsRunning = true;
        }

        private void Pause()
        {
            _isStepping = false;
            IsRunning = false;
        }

        private void Step()
        {
            if (IsRunning)
            {
                return;
            }

            _isStepping = true;
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (!IsRunning && !_isStepping)
            {
                return;
            }

            Simulation.Tick();
            _isStepping = false;

            TimeText = FormatTime(Simulation.WorldTime);
            RunInfoText = FormatRunInfo();
            RefreshDetails();
            WorldUpdated?.Invoke(this, EventArgs.Empty);
        }

        private static string FormatTime(TimeSpan time)
        {
            var days = (int)time.TotalDays;
            return $"Time: {days} days, {time.Hours} hours, {time.Minutes} minutes";
        }

        private string FormatRunInfo() =>
            $"Seed: {Simulation.RunSeed} ({_startupSettings.SeedSource})  Rules: v{WorldSettings.RulesVersion}  Tick: {Simulation.TickCount}  Step: {Simulation.TickDuration.TotalMinutes:g} min  UI: {_startupSettings.TickIntervalMilliseconds} ms  Founding ages: 0–{WorldSimulation.FoundingAgeSpread.TotalDays:g} d  World: {Simulation.Cells.Width}×{Simulation.Cells.Height}";

        private void RefreshDetails()
        {
            var cell = _selectedCell;
            if (cell == null)
            {
                CellHeader = "Cell Details";
                AlgaeText = "Algae: 0";
                TemperatureText = "Temperature: 0C";
                HumidityText = "Humidity: 0%";
            }
            else
            {
                var algae = (cell as FloorWorldCell)?.AlgaeLevel ?? 0;
                CellHeader = $"Cell Details ({(int)cell.Position.X}, {(int)cell.Position.Y})";
                AlgaeText = $"Algae: {algae}";
                TemperatureText = $"Temperature: {(int)cell.Temperature}C";
                HumidityText = $"Humidity: {(int)(cell.Humidity * 100)}%";
            }

            var entity = _selectedEntity;
            HasSelectedEntity = entity != null;
            if (entity == null)
            {
                EntityHeader = "Entity Details";
                EntityName = "Name:";
                EntityNameBrush = FemaleBrush;
                EntityAgeText = "Age:";
                EntityHungerText = "Hunger: 0%";
                EntityHunger = 0;
                EntityThirstText = "Thirst: 0%";
                EntityThirst = 0;
                EntityMetabolismText = "Metabolism:";
                EntityIsChildText = "Is child? no";
                EntityStateText = "State:";
            }
            else
            {
                var displayName = entity.GetType().GetCustomAttribute<DisplayNameAttribute>()?.DisplayName
                    ?? entity.GetType().Name;
                var genderIcon = (entity.Gender == Gender.Male) ? "\u2642" : "\u2640";

                EntityHeader = $"Entity Details ({(int)entity.Position.X}, {(int)entity.Position.Y})";
                EntityName = $"Name: {displayName} ({genderIcon})";
                EntityNameBrush = (entity.Gender == Gender.Male) ? MaleBrush : FemaleBrush;
                EntityAgeText = $"Age: {(int)entity.Age.TotalDays}";
                EntityHungerText = $"Hunger: {(int)(entity.Hunger * 100)}%";
                EntityHunger = entity.Hunger;
                EntityThirstText = $"Thirst: {(int)(entity.Thirst * 100)}%";
                EntityThirst = entity.Thirst;
                EntityMetabolismText = $"Metabolism: {entity.Metabolism}";
                EntityIsChildText = $"Is child? {(entity.IsChild ? "yes" : "no")}";
                EntityStateText = $"State: {entity.ActiveBehavior?.ToString() ?? "None"}";
            }
        }

        private void RaiseCommandStates()
        {
            RunCommand.RaiseCanExecuteChanged();
            PauseCommand.RaiseCanExecuteChanged();
            StepCommand.RaiseCanExecuteChanged();
        }

        #endregion
    }
}
