using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// A device or subsystem that can save and restore its state.
/// </summary>
public interface IM2Stateful
{
    /// <summary>Saves the subsystem state.</summary>
    /// <param name="writer">State writer.</param>
    void Save(IStateWriter writer);

    /// <summary>Restores the subsystem state.</summary>
    /// <param name="reader">State reader bounded to the saved payload.</param>
    void Load(IStateReader reader);
}
