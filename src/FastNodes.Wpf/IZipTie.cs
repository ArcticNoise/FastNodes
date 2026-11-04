using System.Collections;
using System.Windows;

namespace FastNodes
{
    /// <summary>
    /// A zip tie, an item of <see cref="NodeGraphView.ZipTiesSource"/>: the wires in <see cref="Connections"/> run side by side
    /// through <see cref="Position"/>, heading along <see cref="Angle"/>. It is your view-model data, so you save and copy it.
    /// Raise <c>PropertyChanged</c> and make <see cref="Connections"/> observable for live updates; the editor writes
    /// <see cref="Position"/> and <see cref="Angle"/> when the tie is dragged or its wires' nodes move together.
    /// </summary>
    public interface IZipTie
    {
        /// <summary>Center of the tie, in world coordinates.</summary>
        Point Position { get; set; }

        /// <summary>Heading of the wires through the tie, in degrees: 0 is left to right, 90 is downward.</summary>
        double Angle { get; set; }

        /// <summary>Connection items (from <see cref="NodeGraphView.ConnectionsSource"/>) held by the tie. Unknown items are ignored.</summary>
        IList Connections { get; }
    }
}
