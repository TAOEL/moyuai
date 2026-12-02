namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchLayoutProgress
    {
        public BatchLayoutProgress(int arranged, int rows, int pages)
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
