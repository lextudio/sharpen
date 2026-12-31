# What the conversion of every library needs. A repository with a converted library has its own convert.ps1, which imports this module.
$ErrorActionPreference = 'Stop'

function Invoke-Program([string]$program) {
    & $program @args | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$program $($args[0..2] -join ' ') failed." }
}

function Clear-Folder([string]$folder) {
    if ([IO.Directory]::Exists($folder)) { [IO.Directory]::Delete($folder, $true) }
    [void][IO.Directory]::CreateDirectory($folder)
}

function Copy-Folder([string]$from, [string]$to, [string]$files) {
    foreach ($file in [IO.Directory]::GetFiles($from, $files, [IO.SearchOption]::AllDirectories)) {
        $copy = "$to/$([IO.Path]::GetRelativePath($from, $file))"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
        [IO.File]::Copy($file, $copy)
    }
}

<# Deletes files or folders that have to exist: that a list is out of date shows at once. #>
function Remove-Listed([string]$folder, [string[]]$paths) {
    foreach ($path in $paths) {
        if ([IO.Directory]::Exists("$folder/$path")) { [IO.Directory]::Delete("$folder/$path", $true) }
        elseif ([IO.File]::Exists("$folder/$path")) { [IO.File]::Delete("$folder/$path") }
        else { throw "There is no $folder/$path any more." }
    }
}

<# Fetches files from Maven Central, unless they are there, and compares them with their hashes. Gives their paths. #>
function Get-Jars($jars, [string]$folder) {
    [void][IO.Directory]::CreateDirectory($folder)
    foreach ($jar in $jars) {
        $file = "$folder/$([IO.Path]::GetFileName($jar.path))"
        if (-not [IO.File]::Exists($file)) { Invoke-WebRequest "https://repo1.maven.org/maven2/$($jar.path)" -OutFile $file }
        if ((Get-FileHash $file -Algorithm SHA256).Hash -ine $jar.sha256) { throw "$file is not the file that is meant." }
        $file
    }
}

<# The sources of a library as they were at one commit, with a patch. #>
function Get-Sources([string]$repository, [string]$commit, [string]$patch, [string]$folder) {
    if (-not [IO.Directory]::Exists("$folder/.git")) { Invoke-Program git init '-q' $folder }
    Invoke-Program git '-C' $folder fetch '-q' '--depth' '1' $repository $commit
    Invoke-Program git '-C' $folder '-c' 'core.autocrlf=false' checkout '-q' '--force' $commit
    Invoke-Program git '-C' $folder clean '-fdxq'
    Invoke-Program git '-C' $folder apply '--whitespace=nowarn' $patch
}

<# Compiles all Java files of a folder. Their names go into a file, because a command line cannot hold as many. #>
function Invoke-Javac([string]$folder, [string]$output, [string]$classPath) {
    Clear-Folder $output
    $files = [IO.Directory]::GetFiles($folder, '*.java', [IO.SearchOption]::AllDirectories)
    [IO.File]::WriteAllLines("$output.txt", $files.ForEach({ '"' + $_.Replace('\', '/') + '"' }))
    Invoke-Program javac '-nowarn' '-Xlint:none' '-proc:none' '-encoding' 'UTF-8' '-d' $output '-cp' $classPath "@$output.txt"
}

<#
Converts all Java files below $java, which are changed on the way, to C# files below $target.
$classes is a folder with the compiled classes of what the files use besides Java itself; $roots names the namespaces of their packages:
@{ 'org.eclipse.jgit' = 'NGit' }. With $only, just the packages that it names are written; the other files are those of libraries that were
converted before, whose sources have to be there because they decide names.
Each way in which the C# is written as C# rather than as Java is a style of its own, on unless $style turns it off: @{ XmlDocs = $false }.
  Properties  getters and setters of the packages of $roots become properties
  XmlDocs     Javadoc comments become XML documentation
  Await       "await" can wait for futures that tell a listener when they are done
  Constants   constants and enum values are named as in C#: MaxValue for MAX_VALUE
  Events      listeners can be added as handlers of events
  Interfaces  the names of interfaces begin with I
  Enums       groups of constants that -enums names get enums, and overloads that take them
#>
function Convert-Java([string]$java, [string]$classes, [hashtable]$roots, [string]$target, [string[]]$only, [hashtable]$style = @{}, [string]$enums) {
    $styles = 'Properties', 'XmlDocs', 'Await', 'Constants', 'Events', 'Interfaces', 'Enums'
    foreach ($name in $style.Keys) { if ($name -notin $styles) { throw "There is no style $name; there are $($styles -join ', ')." } }
    $off = @($styles.Where({ $style.ContainsKey($_) -and -not $style[$_] }))
    $properties = 'Properties' -in $off ? @() : @($roots.Keys)
    $work = "$PSScriptRoot/work"
    $parser = (Get-Jars ([IO.File]::ReadAllText("$PSScriptRoot/jars.json") | ConvertFrom-Json) "$work/jars") -join [IO.Path]::PathSeparator
    Invoke-Javac "$PSScriptRoot/sharpen" "$work/converter" $parser
    $converter = "$work/converter$([IO.Path]::PathSeparator)$parser"
    # Newer words of Java become older ones, in place. The result is still Java, which javac checks.
    Invoke-Program java '-Xmx6g' '-cp' $converter sharpen.Desugar $java $classes
    Invoke-Javac $java "$work/checked" $classes
    Clear-Folder $target
    Invoke-Program java '-Xmx8g' "-Droots=$($roots.GetEnumerator().ForEach({ "$($_.Key)=$($_.Value)" }) -join ',')" "-Donly=$($only -join ',')" "-Dproperties=$($properties -join ',')" "-Denums=$enums" "-Dstyle.off=$($off -join ',')" '-cp' $converter sharpen.Translator $java $target $classes
}

<# Copies converted files into one folder for each namespace. #>
function Copy-Converted([string]$converted, [string]$target) {
    foreach ($file in [IO.Directory]::GetFiles($converted, '*.cs', [IO.SearchOption]::AllDirectories)) {
        $text = [IO.File]::ReadAllText($file)
        if ($text -cnotmatch '(?m)^namespace ([\w.]+);') {
            if (($text -creplace '(?s)/\*.*?\*/').Trim()) { throw "$file has no namespace." }
            continue  # an annotation, of which nothing is left
        }
        $folder = "$target/$($Matches[1])"
        [void][IO.Directory]::CreateDirectory($folder)
        [IO.File]::Copy($file, "$folder/$([IO.Path]::GetFileName($file))")
    }
}

Export-ModuleMember -Function *
