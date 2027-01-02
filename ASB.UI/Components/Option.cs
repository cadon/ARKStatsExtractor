namespace ASB.UI.Components
{
    public sealed record Option<T>(T Value, string Text, string Detail = null);
}
