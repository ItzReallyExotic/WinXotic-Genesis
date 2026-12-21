// ConsoleHome also contains an Axiom tile. Never initialize an agent in media tests.
namespace GHelper
{
    class SettingsForm : UI.SettingsForm
    {
        public void OpenIntelligence() => throw new NotSupportedException();
    }
}
namespace GHelper.Intelligence
{
    sealed class AtomicCoreHost : Control
    {
        public event Action Activated { add { } remove { } }
    }
    sealed class IntelligenceService
    {
        public static IntelligenceService Shared => throw new NotSupportedException();
        public object Host => throw new NotSupportedException();
    }
    static class IntelligenceWindow
    {
        public static void ShowFor(Control owner, bool activate) => throw new NotSupportedException();
    }
}
