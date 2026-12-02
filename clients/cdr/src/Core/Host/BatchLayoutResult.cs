namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchLayoutResult
    {
        public BatchLayoutResult(int arranged, int rows, int pages)
        {
            Arranged = arranged;
            Rows = rows;
            Pages = pages;
        }

        public int Arranged { get; }
        public int Rows { get; }
        public int Pages { get; }
    }
}
