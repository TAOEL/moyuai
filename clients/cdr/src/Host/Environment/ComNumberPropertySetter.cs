using System;
using System.Globalization;
using System.Reflection;

namespace Moyu.Cdr.Host.Environment
{
    /// <summary>
    /// 按属性名写入 COM 数值属性。
    /// 早期实现把所有非 FontSize 的属性都写成了 Size，导致 SizeWidth/SizeHeight/CenterX/CenterY/RotationAngle 全部失效。
    /// </summary>
    internal static class ComNumberPropertySetter
    {
        public static bool TrySet(object? target, string propertyName, double value)
        {
            if (target == null || string.IsNullOrWhiteSpace(propertyName))
            {
                return false;
            }

            try
            {
                var property = target.GetType().GetProperty(propertyName);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture), null);
                    return true;
                }
            }
            catch
            {
            }

            try
            {
                target.GetType().InvokeMember(
                    propertyName,
                    BindingFlags.SetProperty,
                    null,
                    target,
                    new object[] { value });
                return true;
            }
            catch
            {
            }

            return false;
        }
    }
}
