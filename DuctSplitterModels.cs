using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BCCPlugIn
{
    public enum DuctSplitMode
    {
        FixedLength,  // Фиксированная длина (остаток в конце)
        EvenSegments, // Равномерное деление (все сегменты равны <= заданной длины)
        BothEnds      // С обоих концов к центру (нестандартный сегмент по центру)
    }

    public enum DuctSplitScope
    {
        Selection,    // Выбранные воздуховоды
        ActiveView,   // На активном виде
        EntireProject // Во всем проекте
    }

    public class DuctSplitterOptions : INotifyPropertyChanged
    {
        private double _segmentLengthMm = 1250.0;
        private double _minLastSegmentMm = 200.0;
        private DuctSplitMode _splitMode = DuctSplitMode.FixedLength;
        private DuctSplitScope _scope = DuctSplitScope.Selection;
        private bool _includeRectangular = true;
        private bool _includeRound = true;
        private bool _includeOval = true;
        private string _systemFilter = "Все системы";

        public double SegmentLengthMm
        {
            get => _segmentLengthMm;
            set { _segmentLengthMm = value; OnPropertyChanged(); }
        }

        public double MinLastSegmentMm
        {
            get => _minLastSegmentMm;
            set { _minLastSegmentMm = value; OnPropertyChanged(); }
        }

        public DuctSplitMode SplitMode
        {
            get => _splitMode;
            set { _splitMode = value; OnPropertyChanged(); }
        }

        public DuctSplitScope Scope
        {
            get => _scope;
            set { _scope = value; OnPropertyChanged(); }
        }

        public bool IncludeRectangular
        {
            get => _includeRectangular;
            set { _includeRectangular = value; OnPropertyChanged(); }
        }

        public bool IncludeRound
        {
            get => _includeRound;
            set { _includeRound = value; OnPropertyChanged(); }
        }

        public bool IncludeOval
        {
            get => _includeOval;
            set { _includeOval = value; OnPropertyChanged(); }
        }

        public string SystemFilter
        {
            get => _systemFilter;
            set { _systemFilter = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
