using OldProject;
using System;

namespace OldProject
{
    class Program
    {
        static void Main(string[] args)
        {
            var lexer = new LexerService();

            string sampleCode = "DIM x AS INTEGER = &H1A \n IF x >= 10 THEN ' Це коментар";
            Console.WriteLine("ЗАПУСК СТАРОГО ЛЕКСЕРА");
            var tokens = lexer.AnalyzeSource(sampleCode);

            // Виводимо результати
            foreach (var token in tokens)
            {
                Console.WriteLine($"[{token.Type,-15}] {token.Lexeme,-10} (Рядок: {token.Line}, Стовпець: {token.Col})");
            }

            Console.WriteLine("\nНатисніть будь-яку клавішу для завершення...");
            Console.ReadKey();
        }
    }
}