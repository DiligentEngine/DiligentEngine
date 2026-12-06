namespace Diligent.RHI.Validation;

/// Where validation messages go.
///
/// The Beef declared this as a typealias over a delegate type; C# has the declaration itself, so
/// the file holds the delegate rather than an alias to one.
public delegate void ValidationCallback(ValidationSeverity severity, string message);
