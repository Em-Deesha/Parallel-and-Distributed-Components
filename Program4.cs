using System;
using System.Threading;

class SimpleMultiThreadApp
{
    static int number = -1; 
    static bool newNumber = false;

    static void Main()
    {
        Thread t1 = new Thread(GenerateNumber);
        Thread t2 = new Thread(CalculateSquare);
        Thread t3 = new Thread(CalculateCube);

        t1.Start();
        t2.Start();
        t3.Start();

        Console.WriteLine("Press any key to stop...");
        Console.ReadKey();
    }
    static void GenerateNumber()
    {
        Random random = new Random();
        int i = 1;
        while (i<10)
        {
            number = random.Next(1, 100);
            Console.WriteLine($"\nGenerated number: {number}");
            newNumber = true;
            Thread.Sleep(1000);
            i++;
        }
    }

    static void CalculateSquare()
    {
        while (true)
        {
            if (newNumber && number % 2 == 0)
            {
                Console.WriteLine($"Even Number: {number}, Square: {number * number}");
                newNumber = false;
            }
        }
    }


    static void CalculateCube()
    {
        while (true)
        {
            if (newNumber && number % 2 != 0)
            {
                Console.WriteLine($"Odd Number: {number}, Cube: {number * number * number}");
                newNumber = false;
            }
        }
    }
}