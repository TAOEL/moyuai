using System.Collections.Generic;
using System.Linq;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchLayoutBinding
    {
        public BatchLayoutBinding(string field, string targetType)
            : this(field, targetType, new List<int>())
        {
        }

        public BatchLayoutBinding(string field, string targetType, IEnumerable<int> shapeIds)
        {
            Field = field;
            TargetType = targetType;
            ShapeIds = shapeIds.Where(id => id > 0).Distinct().ToList().AsReadOnly();
        }

        public string Field { get; }
        public string TargetType { get; }
        public IReadOnlyList<int> ShapeIds { get; }
    }
}
