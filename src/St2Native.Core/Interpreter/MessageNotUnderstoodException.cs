namespace St2Native.Core.Interpreter;

/// <summary>A message was sent to a workspace object whose class chain defines no method for it.</summary>
public sealed class MessageNotUnderstoodException(string className, string selector, bool isClassSide)
    : Exception($"{className}{(isClassSide ? " class" : "")} does not understand #{selector}")
{
    public string ClassName { get; } = className;
    public string Selector { get; } = selector;
    public bool IsClassSide { get; } = isClassSide;
}
