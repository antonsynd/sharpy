// Snapshot: Augmented assignment operators (+=, -=, *=)
#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using global::Sharpy;

namespace AugmentedAssignment0001
{
    public static partial class AugmentedAssignment0001Module
    {
        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static int CurrentTemp__field = default!;
        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static byte CurrentTemp__state;
        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static void CurrentTemp__init()
        {
            CurrentTemp__field = 20;
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static void CurrentTemp__slow() => global::Sharpy.StaticInit.Read(ref __host, __Sweep, ref CurrentTemp__state, "current_temp", CurrentTemp__init);
        [global::Sharpy.SharpyStaticStorage(global::Sharpy.StaticStorageKind.Guarded)]
        public static ref int CurrentTemp
        {
            get
            {
                if (!__Swept.Done)
                    CurrentTemp__slow();
                return ref CurrentTemp__field;
            }
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static void CurrentTemp__ensure()
        {
            if (!__Swept.Done)
                CurrentTemp__slow();
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static void CurrentTemp__storeSlow(int value) => global::Sharpy.StaticInit.Store(ref __host, __Sweep, ref CurrentTemp__state, ref CurrentTemp__field, value);
        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static int CurrentTemp__set(int value)
        {
            if (__Swept.Done)
                CurrentTemp__field = value;
            else
                CurrentTemp__storeSlow(value);
            return value;
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static global::System.Runtime.CompilerServices.StrongBox<int>? CurrentTemp__pick()
        {
            if (!__Swept.Done)
            {
                global::Sharpy.StaticInit.Load(ref __host, __Sweep);
                if (!global::Sharpy.StaticInit.IsReady(ref CurrentTemp__state))
                    return new global::System.Runtime.CompilerServices.StrongBox<int>();
            }

            return null;
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static ref int CurrentTemp__out(out global::System.Runtime.CompilerServices.StrongBox<int>? spill)
        {
            spill = CurrentTemp__pick();
            if (spill != null)
                return ref spill.Value!;
            return ref CurrentTemp__field;
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        internal static R CurrentTemp__commit<R>(R result, global::System.Runtime.CompilerServices.StrongBox<int>? spill)
        {
            if (spill != null)
                CurrentTemp__set(spill.Value!);
            return result;
        }

        public static void Main()
        {
            __Load();
#line (6, 5) - (6, 22) 12 "augmented_assignment_0001.spy"
            global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp__set(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp + 5);
#line (7, 5) - (7, 24) 12 "augmented_assignment_0001.spy"
            global::Sharpy.Builtins.Print(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp);
#line (9, 5) - (9, 22) 12 "augmented_assignment_0001.spy"
            global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp__set(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp - 3);
#line (10, 5) - (10, 24) 12 "augmented_assignment_0001.spy"
            global::Sharpy.Builtins.Print(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp);
#line (12, 5) - (12, 22) 12 "augmented_assignment_0001.spy"
            global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp__set(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp * 2);
#line (13, 5) - (13, 24) 12 "augmented_assignment_0001.spy"
            global::Sharpy.Builtins.Print(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp);
#line (15, 5) - (15, 23) 12 "augmented_assignment_0001.spy"
            global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp__set(global::Sharpy.Builtins.FloorDiv(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp, 4));
#line (16, 5) - (16, 24) 12 "augmented_assignment_0001.spy"
            global::Sharpy.Builtins.Print(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp);
#line (18, 5) - (18, 22) 12 "augmented_assignment_0001.spy"
            global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp__set(global::Sharpy.Builtins.FloorMod(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp, 7));
#line (19, 5) - (19, 24) 12 "augmented_assignment_0001.spy"
            global::Sharpy.Builtins.Print(global::AugmentedAssignment0001.AugmentedAssignment0001Module.CurrentTemp);
#line hidden
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static global::Sharpy.StaticInitHost __host;
        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static void __Sweep()
        {
            global::Sharpy.StaticInit.Run(ref CurrentTemp__state, "current_temp", CurrentTemp__init);
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        private static class __Swept
        {
            internal static readonly bool Done;
            static __Swept()
            {
                Done = global::Sharpy.StaticInit.TryLoad(ref __host, __Sweep);
            }
        }

        [global::System.Runtime.CompilerServices.CompilerGenerated]
        [global::Sharpy.SharpyLoadEntry(true)]
        public static void __Load()
        {
            if (!__Swept.Done)
                global::Sharpy.StaticInit.Load(ref __host, __Sweep);
        }
    }
}
#line default
