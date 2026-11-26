namespace Moyu.Cdr.Core.Host
{
    public sealed class SmartTranslateInsertResult
    {
        public SmartTranslateInsertResult(int createdShapeCount)
        {
            CreatedShapeCount = createdShapeCount;
        }

        public int CreatedShapeCount { get; }
    }
}
