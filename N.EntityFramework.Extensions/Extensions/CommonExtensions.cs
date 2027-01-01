using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace N.EntityFramework.Extensions.Extensions
{
    internal static class CommonExtensions
    {
        internal static T Build<T>(this Action<T> buildAction) where T : new()
        {
            if (buildAction == null) throw new ArgumentNullException(nameof(buildAction));
            var parameter = new T();
            buildAction(parameter);
            return parameter;
        }
    }
}