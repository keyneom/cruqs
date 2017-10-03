using System;
using System.Threading.Tasks;

namespace cruqs.helpers
{
    public static class FlatModelExtension
    {
        public static Type SharedModelType<TAggregate, TFlatModel>(this TAggregate source) where TAggregate : IAggregate<TFlatModel> where TFlatModel : IFlatModel
        {
            return typeof(TFlatModel);
        }
    }
}