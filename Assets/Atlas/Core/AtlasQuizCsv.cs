using System;
using System.Globalization;
using System.Text;

namespace Atlas.Core
{
    /// <summary>
    /// Anonymous per-question CSV. No names, device IDs or network transmission.
    /// Save to a user-controlled location only in a runtime adapter.
    /// </summary>
    public static class AtlasQuizCsv
    {
        public static string Serialize(AtlasLearningSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var output = new StringBuilder();
            output.Append("question_id,answer_id,correct,reaction_seconds\r\n");
            foreach (var item in session.Answers)
            {
                output.Append(Quote(item.ExpectedId)).Append(',')
                    .Append(Quote(item.ActualId)).Append(',')
                    .Append(item.Correct ? "1" : "0").Append(',')
                    .Append(item.ReactionSeconds.ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("\r\n");
            }
            return output.ToString();
        }

        private static string Quote(string field) =>
            "\"" + (field ?? string.Empty).Replace("\"", "\"\"") + "\"";
    }
}
