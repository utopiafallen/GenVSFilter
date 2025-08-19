// See https://aka.ms/new-console-template for more information
using System.Text;
using System.Xml;
using FilterInfo = System.Tuple<string, System.Guid>;

string[] IgnoreFolders = 
{
    "build",
    "build_intermediate",
    ".vs",
    ".git",
};

string[] PreserveFilters =
{
    "Source Files",
    "Header Files",
    "Resource Files",
};

// Assume vcxproj is in same directory as solution and that there is only 1 project.
Console.Write("VS Solution Dir: ");
string? solutionDirPath = Console.ReadLine();
if (solutionDirPath == null || solutionDirPath == "")
{
    Console.WriteLine("No solution dir provided, exiting.");
    return;
}

Console.WriteLine($"Got {solutionDirPath}, enumerating directories...");
DirectoryInfo solutionDir = new DirectoryInfo(solutionDirPath);
List<DirectoryInfo> topLevelFolders = [];
foreach (DirectoryInfo subdir in solutionDir.GetDirectories())
{
    if (IgnoreFolders.Contains(subdir.Name))
        continue;

    Console.WriteLine($"Found top-level directory {subdir.Name}");
    topLevelFolders.Add(subdir);
}

List<FilterInfo> createFilters = [];
foreach (DirectoryInfo topLevelFolder in topLevelFolders)
{
    createFilters.Add(new FilterInfo(topLevelFolder.Name, Guid.NewGuid()));
    Console.WriteLine($"Adding filter {topLevelFolder.Name}");
    foreach (DirectoryInfo subdir in topLevelFolder.GetDirectories("*", SearchOption.AllDirectories))
    {
        string relativePath = Path.GetRelativePath(topLevelFolder.FullName, subdir.FullName);
        string filterName = Path.Combine(topLevelFolder.Name, relativePath);
        createFilters.Add(new FilterInfo(filterName, Guid.NewGuid()));
        Console.WriteLine($"Adding filter {filterName}");
    }
}

FileInfo[] vcprojFilters = solutionDir.GetFiles("*.vcxproj.filters");
FileInfo vcprojFilter = vcprojFilters[0];
string vcprojFilterParentPath = vcprojFilter.DirectoryName!;
Console.WriteLine($"Loading {vcprojFilter.Name}");
XmlDocument filterXML = new XmlDocument();
using (XmlReader xmlReader = XmlReader.Create(vcprojFilter.FullName))
{
    filterXML.Load(xmlReader);
}

XmlNodeList itemGroups = filterXML.GetElementsByTagName("ItemGroup");
foreach (XmlNode itemGroup in itemGroups)
{
    if (itemGroup.FirstChild!.Name == "Filter")
    {
        foreach (XmlNode existingFilter in itemGroup.ChildNodes)
        {
            FilterInfo? filterToCreate = createFilters.Find((val) => val.Item1 == existingFilter.Attributes!.GetNamedItem("Include")!.Value);
            if (filterToCreate != null)
                createFilters.Remove(filterToCreate); // Filter already exists.
        }

        foreach (FilterInfo filterInfo in createFilters)
        {
            XmlNode newFilterNode = filterXML.CreateNode(XmlNodeType.Element, "Filter", "http://schemas.microsoft.com/developer/msbuild/2003");
            XmlAttribute includeAttrib = filterXML.CreateAttribute("Include");
            includeAttrib.Value = filterInfo.Item1;
            newFilterNode.Attributes!.Append(includeAttrib);

            XmlNode uniqueIdNode = filterXML.CreateNode(XmlNodeType.Element, "UniqueIdentifier", "http://schemas.microsoft.com/developer/msbuild/2003");
            uniqueIdNode.InnerText = $"{{{filterInfo.Item2}}}";
            newFilterNode.AppendChild(uniqueIdNode);
            itemGroup.AppendChild(newFilterNode);
        }
    }
    else if (itemGroup.FirstChild.Name == "ClCompile" || itemGroup.FirstChild.Name == "ClInclude" || itemGroup.FirstChild.Name == "None") // Fix up existing files to align with path-based filters.
    {
        foreach (XmlNode existingItem in itemGroup.ChildNodes)
        {
            string relativeFilePath = existingItem.Attributes!.GetNamedItem("Include")!.Value!;
            string relativeDir = Path.GetDirectoryName(relativeFilePath)!;
            if (relativeDir == "")
                continue;

            XmlNode filterForItem = (existingItem.FirstChild == null) ? filterXML.CreateNode(XmlNodeType.Element, "Filter", "http://schemas.microsoft.com/developer/msbuild/2003") : existingItem.FirstChild;
            filterForItem.InnerText = relativeDir;
            if (existingItem.FirstChild == null)
                existingItem.AppendChild(filterForItem);
        }
    }
}

// Configure XmlWriterSettings for pretty-printing
XmlWriterSettings settings = new XmlWriterSettings
{
    Indent = true, // Enable indentation
    IndentChars = "    ", // Use 4 spaces for indentation (or "\t" for tabs)
    NewLineOnAttributes = true, // Place each attribute on a new line
    OmitXmlDeclaration = false, // Include or omit the XML declaration
    Encoding = Encoding.UTF8,
};

//// Use a StringBuilder to capture the output for debugging
//StringBuilder sb = new StringBuilder();

//// Create an XmlWriter with the specified settings
//using (XmlWriter writer = XmlWriter.Create(sb, settings))
//{
//    filterXML.Save(writer); // Write the XML document to the StringBuilder
//}

//Console.WriteLine(sb.ToString());

if (!File.Exists(vcprojFilter.FullName + ".backup"))
    vcprojFilter.CopyTo(vcprojFilter.FullName + ".backup");

using (XmlWriter writer = XmlWriter.Create(vcprojFilter.FullName, settings))
{
    filterXML.Save(writer); // Write the XML document to the file
}
Console.WriteLine($"{vcprojFilter.Name} updated with new filters and existing items have had their filters adjusted!");