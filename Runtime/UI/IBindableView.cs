namespace UI
{
    /// <summary>
    /// A view that gets its data from the outside instead of keeping it as its source of truth. The controller (or
    /// the view service on show, and again after a rebuild for a new layout) calls <see cref="Bind"/>; the view
    /// only displays what it got. A view can then be destroyed and recreated at any time without losing state.
    /// </summary>
    /// <remarks>Implement <see cref="IBindableView{TData}"/> to get a typed <c>Bind</c>.</remarks>
    public interface IBindableView : IView
    {
        /// <summary>Shows <paramref name="data"/>. Can be called again at any time with new data, or with null to
        /// clear. Must not start show/hide animations.</summary>
        void Bind(IViewData data);
    }

    /// <summary>Typed form of <see cref="IBindableView"/>.</summary>
    public interface IBindableView<in TData> : IBindableView where TData : class, IViewData
    {
        /// <inheritdoc cref="IBindableView.Bind"/>
        void Bind(TData data);

        void IBindableView.Bind(IViewData data)
        {
            if (data != null && data is not TData)
                throw new System.InvalidCastException(
                    $"{GetType().Name} binds {typeof(TData).Name}, but got {data.GetType().Name}.");

            Bind(data as TData);
        }
    }

    /// <summary>
    /// Purely UI-local state that should survive a rebuild (scroll position, selected tab, text field contents).
    /// Before a view is replaced, <see cref="Capture"/> is called on the old instance and <see cref="Restore"/> on
    /// the new one, after <see cref="IBindableView.Bind"/>. Game state belongs to controllers, not here.
    /// </summary>
    public interface ICapturableViewState
    {
        /// <returns>Any object; it's only passed back to <see cref="Restore"/> of a new instance of the same view.</returns>
        object Capture();

        void Restore(object state);
    }
}
