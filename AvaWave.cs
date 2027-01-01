using Microsoft.Maui.Graphics;
namespace AVATranscribe;

internal sealed class AvaWave : IDrawable
{
    const int N = 72;
    readonly float[] peaks = new float[N];
    readonly float[] frame = new float[N];
    readonly Color mint = Color.FromArgb("#61E8CD"), blue = Color.FromArgb("#739EFA"),
        hot = Color.FromArgb("#FF796B"), grid = Color.FromArgb("#2C3B55");
    int head;
    long samples;
    public long Samples => Interlocked.Read(ref samples);
    public void Add(short[] data, int count)
    {
        int peak = 0;
        for (int i = 0; i < count; i++) peak = Math.Max(peak, Math.Abs((int)data[i]));
        lock (peaks)
        {
            peaks[head] = peak / 32768f;
            head = (head + 1) % N;
        }
        Interlocked.Add(ref samples, count);
    }
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        lock (peaks)
            for (int i = 0; i < N; i++) frame[i] = peaks[(head + i) % N];
        float step = dirtyRect.Width / N, mid = dirtyRect.Height / 2;
        canvas.StrokeColor = grid;
        canvas.StrokeSize = 1;
        for (int i = 1; i < 4; i++)
            canvas.DrawLine(0, mid*i/2, dirtyRect.Width, mid*i/2);
        for (int i = 0; i < N; i++)
        {
            float a = frame[i], half = Math.Max(1.4f, MathF.Sqrt(a)*(mid-3));
            canvas.FillColor = a > .97f ? hot : i < N/3 ? blue : mint;
            canvas.FillRoundedRectangle(step*(i+.18f), mid-half, step*.64f, half*2, 1.4f);
        }
    }
}
