using System;

namespace AudioProtheses.Tests
{
    public static class RunnerTests
    {
        public static void CheckNearAcceptsWithinTolerance()
        {
            Check.Near(1.0005, 1.0, 0.001, "x");
        }

        public static void CheckNearRejectsOutside()
        {
            bool raised = false;
            try
            {
                Check.Near(1.1, 1.0, 0.001, "x");
            }
            catch (TestFailure ex)
            {
                raised = true;
                Check.True(ex.Message.Contains("x"), "le message contient le libellé");
            }
            Check.True(raised, "Near lève TestFailure hors tolérance");
        }
    }
}
