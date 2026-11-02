namespace FastNodes.Core
{
    /// <summary>
    /// A custom pointer gesture, such as a knife cut. Tools are asked in order on every press while the editor is idle;
    /// the first that accepts owns the gesture until <see cref="End"/>.
    /// </summary>
    public interface IInteractionTool
    {
        /// <summary>Return true to take the gesture. <paramref name="hit"/> is what lies under <paramref name="world"/>.</summary>
        bool TryBegin(HitResult hit, Vec world, EPointerButton button, EInputModifiers modifiers);

        void Move(Vec world);

        /// <summary>The button was released, or the gesture was cancelled (Escape, lost capture).</summary>
        void End(Vec world, bool cancelled);
    }
}
