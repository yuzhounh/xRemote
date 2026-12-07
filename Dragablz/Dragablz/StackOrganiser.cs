using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Dragablz.Core;

namespace Dragablz
{
    public abstract class StackOrganiser : IItemsOrganiser
    {
        private readonly Orientation _orientation;
        private readonly double _itemOffset;
        private readonly Func<DragablzItem, double> _getDesiredSize;
        private readonly Func<DragablzItem, double> _getLocation;
        private readonly DependencyProperty _canvasDependencyProperty;
        private readonly Action<DragablzItem, double> _setLocation;

        private readonly Dictionary<DragablzItem, double> _activeStoryboardTargetLocations =
            new Dictionary<DragablzItem, double>();
        private readonly Dictionary<DragablzItem, Storyboard> _activeStoryboards =
            new Dictionary<DragablzItem, Storyboard>();
        private DragablzItem? _dragItem;
        private int _dragSlot;
        private int _incomingSlot = -1;
        private double _incomingWidth;
        private bool _animateIncoming;
        private const double ReorderHysteresis = 4.0;
        private const double TabAnimationMilliseconds = 200;

        protected StackOrganiser(Orientation orientation, double itemOffset = 0)
        {
            _orientation = orientation;
            _itemOffset = itemOffset;

            switch (orientation)
            {
                case Orientation.Horizontal:
                    _getDesiredSize = item => item.DesiredSize.Width;
                    _getLocation = item => item.X;
                    _setLocation = (item, coord) => item.SetCurrentValue(DragablzItem.XProperty, coord);
                    _canvasDependencyProperty = Canvas.LeftProperty;
                    break;
                case Orientation.Vertical:
                    _getDesiredSize = item => item.DesiredSize.Height;
                    _getLocation = item => item.Y;
                    _setLocation = (item, coord) => item.SetCurrentValue(DragablzItem.YProperty, coord);
                    _canvasDependencyProperty = Canvas.TopProperty;
                    break;
                default:
                    throw new ArgumentOutOfRangeException("orientation");
            }
        }

        #region LocationInfo

        private class LocationInfo
        {
            private readonly DragablzItem _item;
            private readonly double _start;
            private readonly double _mid;
            private readonly double _end;

            public LocationInfo(DragablzItem item, double start, double mid, double end)
            {
                _item = item;
                _start = start;
                _mid = mid;
                _end = end;
            }

            public double Start
            {
                get { return _start; }
            }

            public double Mid
            {
                get { return _mid; }
            }

            public double End
            {
                get { return _end; }
            }

            public DragablzItem Item
            {
                get { return _item; }
            }
        }

        #endregion

        public virtual Orientation Orientation => _orientation;

        public virtual void Organise(DragablzItemsControl requestor, Size measureBounds, IEnumerable<DragablzItem> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            OrganiseInternal(
                requestor, 
                measureBounds,
                items.Select((di, idx) => new Tuple<int, DragablzItem>(idx, di))
                        .OrderBy(tuple => tuple,
                            MultiComparer<Tuple<int, DragablzItem>>.Ascending(tuple => _getLocation(tuple.Item2))
                                .ThenAscending(tuple => tuple.Item1))
                        .Select(tuple => tuple.Item2));            
        }

        public virtual void Organise(DragablzItemsControl requestor, Size measureBounds, IOrderedEnumerable<DragablzItem> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            OrganiseInternal(
                requestor,
                measureBounds,
                items);
        }

        private void OrganiseInternal(DragablzItemsControl requestor, Size measureBounds,
            IEnumerable<DragablzItem> items)
        {
            var orderedItems = items.ToList();
            if (_dragItem != null && _dragItem.IsDragging && orderedItems.Contains(_dragItem))
            {
                OrganiseOnDrag(requestor, measureBounds, orderedItems.Except(new[] { _dragItem }), _dragItem);
                return;
            }
            var currentCoord = 0.0;
            var z = int.MaxValue;
            var logicalIndex = 0;
            foreach (var newItem in orderedItems)
            {
                if (logicalIndex == _incomingSlot)
                    currentCoord += _incomingWidth;
                Panel.SetZIndex(newItem, newItem.IsSelected ? int.MaxValue : --z);
                if (_incomingSlot >= 0 || _animateIncoming) SendToLocation(newItem, currentCoord);
                else SetLocation(newItem, currentCoord);
                newItem.LogicalIndex = logicalIndex++;
                newItem.Measure(measureBounds);
                var desiredSize = _getDesiredSize(newItem);
                if (desiredSize == 0.0) desiredSize = 1.0; //no measure? create something to help sorting
                currentCoord += desiredSize + _itemOffset;
            }
            _animateIncoming = false;
        }

        internal void PreviewIncoming(int slot, double width)
        {
            _animateIncoming = _incomingSlot != slot || _animateIncoming;
            _incomingSlot = slot;
            _incomingWidth = width;
        }

        public virtual void OrganiseOnMouseDownWithin(DragablzItemsControl requestor, Size measureBounds,
            List<DragablzItem> siblingItems, DragablzItem dragablzItem)
        {

        }

        private IDictionary<DragablzItem, LocationInfo> _siblingItemLocationOnDragStart = new Dictionary<DragablzItem, LocationInfo>();

        public virtual void OrganiseOnDragStarted(DragablzItemsControl requestor, Size measureBounds,
            IEnumerable<DragablzItem> siblingItems, DragablzItem dragItem)
        {
            if (siblingItems == null) throw new ArgumentNullException("siblingItems");
            if (dragItem == null) throw new ArgumentNullException("dragItem");

            _siblingItemLocationOnDragStart = siblingItems.Select(GetLocationInfo).ToDictionary(loc => loc.Item);
            _dragItem = dragItem;
            _dragSlot = _siblingItemLocationOnDragStart.Values.Count(loc => loc.Start < _getLocation(dragItem));
            StopAnimation(dragItem);
        }

        private List<DragablzItem> DragOrder(DragablzItemsControl requestor,
            IEnumerable<DragablzItem> siblings, DragablzItem dragItem)
        {
            var ordered = siblings.OrderBy(item => _siblingItemLocationOnDragStart.TryGetValue(item, out var original)
                ? original.Start : GetLocationInfo(item).Start).ToList();
            var positions = new List<double> { 0.0 };
            foreach (var item in ordered)
                positions.Add(positions.Last() + _getDesiredSize(item) + _itemOffset);
            var minimum = Math.Min(requestor.FixedItemCount, ordered.Count);
            _dragSlot = Math.Max(minimum, Math.Min(_dragSlot, ordered.Count));
            var location = _getLocation(dragItem);
            var candidate = Enumerable.Range(minimum, ordered.Count - minimum + 1)
                .OrderBy(index => Math.Abs(positions[index] - location)).First();
            if (Math.Abs(positions[candidate] - location) + ReorderHysteresis < Math.Abs(positions[_dragSlot] - location))
                _dragSlot = candidate;
            ordered.Insert(_dragSlot, dragItem);
            return ordered;
        }

        public virtual void OrganiseOnDrag(DragablzItemsControl requestor, Size measureBounds,
            IEnumerable<DragablzItem> siblingItems, DragablzItem dragItem)
        {
            if (siblingItems == null) throw new ArgumentNullException("siblingItems");
            if (dragItem == null) throw new ArgumentNullException("dragItem");

            var currentItems = DragOrder(requestor, siblingItems, dragItem);

            var currentCoord = 0.0;
            var zIndex = int.MaxValue;
            foreach (var item in currentItems)
            {
                if (!Equals(item, dragItem))
                {
                    SendToLocation(item, currentCoord);
                    Panel.SetZIndex(item, --zIndex);
                }
                currentCoord += _getDesiredSize(item) + _itemOffset;
            }
            Panel.SetZIndex(dragItem, int.MaxValue);
        }

        public virtual void OrganiseOnDragCompleted(DragablzItemsControl requestor, Size measureBounds,
            IEnumerable<DragablzItem> siblingItems, DragablzItem dragItem)
        {
            if (siblingItems == null) throw new ArgumentNullException("siblingItems");
            var currentItems = DragOrder(requestor, siblingItems, dragItem);
            _dragItem = null;

            var currentCoord = 0.0;
            var z = int.MaxValue;
            var logicalIndex = 0;
            foreach (var item in currentItems)
            {
                SendToLocation(item, currentCoord);
                currentCoord += _getDesiredSize(item) + _itemOffset;
                Panel.SetZIndex(item, --z);
                item.LogicalIndex = logicalIndex++;
            }
            Panel.SetZIndex(dragItem, int.MaxValue);
            _siblingItemLocationOnDragStart.Clear();
        }

        public virtual Point ConstrainLocation(DragablzItemsControl requestor, Size measureBounds, Point itemCurrentLocation,
            Size itemCurrentSize, Point itemDesiredLocation, Size itemDesiredSize)
        {
            var fixedItems = requestor.FixedItemCount;
            var lowerBound = fixedItems == 0
                ? -1d
                : GetLocationInfo(requestor.DragablzItems()
                    .Take(fixedItems)
                    .Last()).End + _itemOffset - 1;

            return new Point(
                _orientation == Orientation.Vertical
                    ? 0
                    : Math.Min(Math.Max(lowerBound, itemDesiredLocation.X), Math.Max(lowerBound, measureBounds.Width - itemDesiredSize.Width)),
                _orientation == Orientation.Horizontal
                    ? 0
                    : Math.Min(Math.Max(lowerBound, itemDesiredLocation.Y), Math.Max(lowerBound, measureBounds.Height - itemDesiredSize.Height))
                );
        }

        public virtual Size Measure(DragablzItemsControl requestor, Size availableSize, IEnumerable<DragablzItem> items)
        {
            if (items == null) throw new ArgumentNullException("items");

            var size = new Size(double.PositiveInfinity, double.PositiveInfinity);

            double width = 0, height = 0;
            var isFirst = true;
            foreach (var dragablzItem in items)
            {
                dragablzItem.Measure(size);
                if (_orientation == Orientation.Horizontal)
                {
                    width += !dragablzItem.IsLoaded ? dragablzItem.DesiredSize.Width : dragablzItem.ActualWidth;
                    if (!isFirst)
                        width += _itemOffset;
                    height = Math.Max(height,
                        !dragablzItem.IsLoaded ? dragablzItem.DesiredSize.Height : dragablzItem.ActualHeight);
                }
                else
                {
                    width = Math.Max(width,
                        !dragablzItem.IsLoaded ? dragablzItem.DesiredSize.Width : dragablzItem.ActualWidth);
                    height += !dragablzItem.IsLoaded ? dragablzItem.DesiredSize.Height : dragablzItem.ActualHeight;
                    if (!isFirst)
                        height += _itemOffset;
                }

                isFirst = false;
            }

            if (_incomingSlot >= 0)
            {
                if (_orientation == Orientation.Horizontal) width += _incomingWidth;
                else height += _incomingWidth;
            }
            return new Size(Math.Max(width, 0), Math.Max(height, 0));
        }

        public virtual IEnumerable<DragablzItem> Sort(IEnumerable<DragablzItem> items)
        {
            if (items == null) throw new ArgumentNullException("items");

            return items.OrderBy(i => GetLocationInfo(i).Start);
        }

        private void SetLocation(DragablzItem dragablzItem, double location)
        {
            if (!_activeStoryboardTargetLocations.TryGetValue(dragablzItem, out var target)
                || Math.Abs(target - location) >= 1.0)
                StopAnimation(dragablzItem);
            _setLocation(dragablzItem, location);
        }

        private double VisualLocation(DragablzItem item)
        {
            var location = (double)item.GetValue(_canvasDependencyProperty);
            return double.IsNaN(location) ? _getLocation(item) : location;
        }

        private void StopAnimation(DragablzItem item)
        {
            if (!_activeStoryboards.TryGetValue(item, out var storyboard)) return;
            var current = VisualLocation(item);
            storyboard.Remove(item);
            _activeStoryboards.Remove(item);
            _activeStoryboardTargetLocations.Remove(item);
            _setLocation(item, current);
        }

        private void SendToLocation(DragablzItem dragablzItem, double location)
        {
            double activeTarget;
            if (_activeStoryboardTargetLocations.TryGetValue(dragablzItem, out activeTarget)
                && Math.Abs(activeTarget - location) < 1.0)
            {
                return;
            }

            var current = VisualLocation(dragablzItem);
            StopAnimation(dragablzItem);
            _setLocation(dragablzItem, location);
            if (Math.Abs(current - location) < 1.0) return;
            _activeStoryboardTargetLocations[dragablzItem] = location;

            var storyboard = new Storyboard {FillBehavior = FillBehavior.Stop};
            storyboard.WhenComplete(sb =>
            {
                if (!_activeStoryboards.TryGetValue(dragablzItem, out var active) || active != sb) return;
                sb.Remove(dragablzItem);
                _activeStoryboards.Remove(dragablzItem);
                _activeStoryboardTargetLocations.Remove(dragablzItem);
            });

            var timeline = new DoubleAnimationUsingKeyFrames();
            timeline.SetValue(Storyboard.TargetPropertyProperty, new PropertyPath(_canvasDependencyProperty));
            timeline.KeyFrames.Add(new DiscreteDoubleKeyFrame(current, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            timeline.KeyFrames.Add(
                new EasingDoubleKeyFrame(location, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(TabAnimationMilliseconds)))
                {
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
                });
            storyboard.Children.Add(timeline);
            _activeStoryboards[dragablzItem] = storyboard;
            storyboard.Begin(dragablzItem, HandoffBehavior.SnapshotAndReplace, true);
        }

        private LocationInfo GetLocationInfo(DragablzItem item)
        {
            var size = _getDesiredSize(item);
            double startLocation;
            if (!_activeStoryboardTargetLocations.TryGetValue(item, out startLocation))
                startLocation = _getLocation(item);
            var midLocation = startLocation + size / 2;
            var endLocation = startLocation + size;

            return new LocationInfo(item, startLocation, midLocation, endLocation);
        }
    }
}
