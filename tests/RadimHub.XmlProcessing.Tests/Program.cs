if (args is ["bench", var size, var shape] && shape is "dense" or "sparse")
    Qualification.Run(int.Parse(size), shape == "dense");
else if (args is ["worker"]) Worker.Run();
else if (args.Length == 0) Tests.Run();
else throw new ArgumentException("Unknown test mode");
