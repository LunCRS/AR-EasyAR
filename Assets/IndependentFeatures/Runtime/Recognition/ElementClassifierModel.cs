using System;
using System.Linq;
using TensorFlowLite;

namespace IndependentFeatures.Recognition
{
    public sealed class ElementClassifierModel : IDisposable
    {
        private Interpreter interpreter;
        public int Width { get; private set; }
        public int Height { get; private set; }
        public string[] Labels { get; }
        public float[] Input { get; private set; }
        public float[] Scores { get; private set; }
        public int BestIndex { get; private set; }
        public string Label => Labels[BestIndex];
        public float Confidence => Scores[BestIndex];
        public string TensorDescription { get; private set; }
        public ClassifierInputRange InputRange { get; }

        public ElementClassifierModel(byte[] model, string labels, int threads = 2, ClassifierInputRange inputRange = ClassifierInputRange.ZeroToOne)
        {
            InputRange = inputRange;
            Labels = ClassifierPreprocess.Labels(labels);
            if (model == null || model.Length < 8 || model[4] != 'T' || model[5] != 'F' || model[6] != 'L' || model[7] != '3')
                throw new ArgumentException("Not a TFLite FlatBuffer model.");
            var options = new InterpreterOptions { threads = threads };
            try
            {
                interpreter = new Interpreter(model, options);
                if (interpreter.GetInputTensorCount() != 1 || interpreter.GetOutputTensorCount() != 1)
                    throw new NotSupportedException("Expected one image input and one score output.");
                var input = interpreter.GetInputTensorInfo(0);
                if (input.type != Interpreter.DataType.Float32 || input.shape.Length != 4 || input.shape[0] != 1 ||
                    input.shape[1] <= 0 || input.shape[2] <= 0 || input.shape[3] != 3)
                    throw new NotSupportedException("Expected float32 [1,H,W,3] RGB model.");
                Height = input.shape[1]; Width = input.shape[2];
                interpreter.AllocateTensors();
                var output = interpreter.GetOutputTensorInfo(0);
                if (output.type != Interpreter.DataType.Float32 || !output.shape.SequenceEqual(new[] { 1, Labels.Length }))
                    throw new NotSupportedException("Model score shape does not match labels.");
                Input = new float[Width * Height * 3]; Scores = new float[Labels.Length];
                TensorDescription = $"Float32 [1,{Height},{Width},3] RGB {(InputRange == ClassifierInputRange.ZeroTo255 ? "0..255" : "0..1")} -> [1,{Labels.Length}]";
            }
            catch { if (interpreter != null) Dispose(); else options.Dispose(); throw; }
        }
        public void Invoke()
        {
            if (interpreter == null) throw new ObjectDisposedException(nameof(ElementClassifierModel));
            // Reuse these exact arrays: upstream Interpreter pins arrays by tensor index.
            interpreter.SetInputTensorData(0, Input); interpreter.Invoke(); interpreter.GetOutputTensorData(0, Scores);
            NormalizeScores(Scores);
            BestIndex = 0;
            for (int i = 0; i < Scores.Length; i++)
            {
                if (float.IsNaN(Scores[i]) || float.IsInfinity(Scores[i])) throw new InvalidOperationException("Non-finite classifier score.");
                if (Scores[i] > Scores[BestIndex]) BestIndex = i;
            }
        }
        // New delivery may emit logits. Publish finite probabilities to both UI and reward gates.
        public static void NormalizeScores(float[] scores)
        {
            if (scores == null || scores.Length == 0) throw new ArgumentException("Empty model scores.");
            float sum = 0, max = float.NegativeInfinity;
            bool probabilities = true;
            foreach (float value in scores)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("Non-finite classifier score.");
                sum += value; max = Math.Max(max, value);
                probabilities &= value >= 0 && value <= 1;
            }
            if (probabilities && sum > .95f && sum < 1.05f) return;
            sum = 0;
            for (int i = 0; i < scores.Length; i++) { scores[i] = (float)Math.Exp(Math.Max(-80, scores[i] - max)); sum += scores[i]; }
            for (int i = 0; i < scores.Length; i++) scores[i] /= sum;
        }
        public void Dispose() { if (interpreter == null) return; interpreter.Dispose(); interpreter = null; }
    }
}
