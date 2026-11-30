using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace AudioProtheses.Tests
{
    public class TestFailure : Exception
    {
        public TestFailure(string message) : base(message) { }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DeviceAttribute : Attribute { }

    public static class Check
    {
        public static void True(bool cond, string what)
        {
            if (!cond) throw new TestFailure(what + " : attendu vrai, obtenu faux");
        }

        public static void Near(double actual, double expected, double tol, string what)
        {
            if (double.IsNaN(actual) || Math.Abs(actual - expected) > tol)
            {
                throw new TestFailure(string.Format(CultureInfo.InvariantCulture,
                    "{0} : attendu {1} (±{2}), obtenu {3}", what, expected, tol, actual));
            }
        }

        public static void Equal<T>(T actual, T expected, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
            {
                throw new TestFailure(string.Format(CultureInfo.InvariantCulture,
                    "{0} : attendu {1}, obtenu {2}", what, expected, actual));
            }
        }
    }

    public static class TestRunner
    {
        public static int Run(string filter, bool includeDevice, TextWriter output)
        {
            int passed = 0, failed = 0, skipped = 0;
            Type[] types = typeof(TestRunner).Assembly.GetTypes()
                .Where(t => t.IsClass && t.IsPublic && t.Namespace == "AudioProtheses.Tests" && t.Name.EndsWith("Tests"))
                .OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();

            foreach (Type type in types)
            {
                MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Where(m => m.ReturnType == typeof(void) && m.GetParameters().Length == 0)
                    .OrderBy(m => m.Name, StringComparer.Ordinal).ToArray();
                foreach (MethodInfo method in methods)
                {
                    string name = type.Name + "." + method.Name;
                    if (!string.IsNullOrEmpty(filter) && name.IndexOf(filter, StringComparison.Ordinal) < 0) continue;

                    if (method.GetCustomAttributes(typeof(DeviceAttribute), false).Length > 0 && !includeDevice)
                    {
                        skipped++;
                        output.WriteLine("SAUTÉ (matériel) " + name);
                        continue;
                    }

                    try
                    {
                        method.Invoke(null, null);
                        passed++;
                        output.WriteLine("OK  " + name);
                    }
                    catch (TargetInvocationException tie)
                    {
                        failed++;
                        Exception inner = tie.InnerException ?? tie;
                        string msg = inner is TestFailure ? inner.Message : inner.GetType().Name + " : " + inner.Message;
                        output.WriteLine("ÉCHEC " + name + " : " + msg);
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        output.WriteLine("ÉCHEC " + name + " : " + ex.Message);
                    }
                }
            }

            if (passed + failed + skipped == 0)
            {
                output.WriteLine("ÉCHEC Aucun test exécuté (filtre : " + (string.IsNullOrEmpty(filter) ? "aucun" : filter) + ")");
                return 1;
            }

            output.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0} réussis, {1} échec{2}", passed, failed, skipped > 0 ? ", " + skipped + " sauté(s)" : ""));
            return failed;
        }
    }
}
