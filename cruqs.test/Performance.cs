using System;
using Xunit;
using cruqs.helpers;
using System.Threading;
using System.Diagnostics;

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
        public void GetterPerformance()
        {
            Console.WriteLine("Get");
            var t = new TestFlatModel()
            {
                StringData = "RandomString"
            };

            var start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                var stringDataVal = t.StringData;
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000) + " :Direct");
            
            var stringData = t.GetType().GetCachedProperty("StringData");

            var getterMethod = stringData.GetGetMethod();
            var p = new object[0];
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                var stringDataVal = getterMethod.Invoke(t, p);
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionInvoke");

            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                var stringDataVal = stringData.GetValue(t,p);
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionValue");

            var stringDataGetter = stringData.PropertyGetter<TestFlatModel>();
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                var stringDataVal = stringDataGetter(t);
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :Delegate");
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
            for (var i = 0; i < 1000000; i++)
            {
                t.StringData = "1";
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :Direct");
            
            var stringData = t.GetType().GetCachedProperty("StringData");

            var setterMethod = stringData.GetSetMethod();
            var p = new object[1]{"1"};
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                setterMethod.Invoke(t,p);
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionInvoke");

            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                stringData.SetValue(t,"1");
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :ReflectionValue");

            var stringDataSetter = stringData.PropertySetter<TestFlatModel>();
            start = DateTime.UtcNow.Ticks;
            for (var i = 0; i < 1000000; i++)
            {
                stringDataSetter(t, "1");
            }
            Console.WriteLine(((DateTime.UtcNow.Ticks - start)/10000)+" :Expression");
        }
    }
}
