using System.IO;
using System.Resources;
class Assets{static void Main(){using(var w=new ResourceWriter(@"..\Build\IntelCheck.g.resources"))foreach(var f in new[]{"logo.png","intelcheck.ico"})w.AddResource(f,File.OpenRead(f),true);}}
