using System;
using Xunit;
using cruqs.helpers;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

namespace cruqs.test
{
    public class Performance
    {
        class TestFlatModel
        {
            public string StringData { get; set; }
            public bool BooleanData { get; set; }
            public double DoubleData { get; set; }
            public int IntegerData { get; set; }
            public DateTime DateTimeData { get; set; }
            public Guid GuidData { get; set; }
        }

        [Fact]
        public void UpdatePerformance()
        {
            //while(!Debugger.IsAttached) Thread.Sleep(500);
            Console.WriteLine("Update");
            var t = new TestFlatModel()
            {
                StringData = "RandomString"
            };
            var u = new Dictionary<string, string>()
            {
                {"StringData", "Updated!"}
            };
            var u2 = new Dictionary<string, string>()
            {
                {"StringData", "Updated again!"}
            };
            
            Time(() =>
            {
                typeof(TestFlatModel).Update(t, u);
            }, "Update");
        }

        [Fact]
        public void GetterPerformance()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            Console.WriteLine("Get");
            var t = new TestFlatModel()
            {
                StringData = "RandomString"
            };

            Time(() =>
            {
                var stringDataVal = t.StringData;
            }, "Direct");

            var p = new object[0];
            Time(() =>
            {
                var stringData = t.GetType().GetProperty("StringData");
                var getterMethod = stringData.GetGetMethod();
                var stringDataVal = getterMethod.Invoke(t, p);
            }, "ReflectionInvoke");

            Time(() =>
            {
                var stringData = t.GetType().GetProperty("StringData");
                var stringDataVal = stringData.GetValue(t,p);
            }, "ReflectionValue");
            
            var stringDataCached = t.GetType().GetCachedProperties();
            Time(() =>
            {
                var stringDataGetter = stringDataCached["StringData"].PropertyGetter<TestFlatModel>();
                var stringDataVal = stringDataGetter(t);
            }, "Delegate");
        }

        [Fact]
        public void SetterPerformance()
        {
            // while(!Debugger.IsAttached) Thread.Sleep(500);
            Console.WriteLine("Set");
            var t = new TestFlatModel()
            {
                StringData = "RandomString"
            };

            var start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 10000000; i++)
            {
                t.StringData = "1";
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :Direct");
            
            var p = new object[1]{"1"};
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 10000000; i++)
            {
                var stringData = t.GetType().GetCachedProperty("StringData");
                var setterMethod = stringData.GetSetMethod();
                setterMethod.Invoke(t,p);
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionInvoke");

            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 10000000; i++)
            {
                var stringData = t.GetType().GetCachedProperty("StringData");
                stringData.SetValue(t,"1");
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionValue");

            var properties = t.GetType().GetCachedProperties();
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 10000000; i++)
            {
                var stringDataSetter = properties["StringData"].PropertySetter<TestFlatModel>();
                stringDataSetter(t, "1");
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :Expression");
        }
        
        void Time(Action thingToTime, string name, int numberOfRuns = 10000000)
        {
            var start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < numberOfRuns; i++)
            {
                thingToTime();
            }
            Console.WriteLine($"{((DateTime.UtcNow.Ticks - start)/10000)} :{name}");
        }
    }
}
