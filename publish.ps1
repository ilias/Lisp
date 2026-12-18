param(
	[switch]$SkipContainer,
	[ValidatePattern("^[a-z0-9][a-z0-9._/-]*$")]
	[string]$ContainerImage = "lisp",
	[ValidatePattern("^[a-z0-9][a-z0-9._/-]*$")]
	[string]$WebContainerImage = "lisp-web",
	[ValidatePattern("^[a-z0-9][a-z0-9._/-]*$")]
	[string]$dockerRegistry = "iliasmavreas",
	[switch]$GeneratePdf = $true
)

$ErrorActionPreference = "Stop"

$repoRoot = $PSScriptRoot
Push-Location $repoRoot

$publishTargets = @("win-x64", "linux-x64", "osx-x64", "osx-arm64")
# NB: /p:NoWarn on the command line replaces (not appends to) $(NoWarn) from the csproj,
# so NU1902 must be repeated here or the Lisp.csproj suppression is lost during publish.
$publishCommonArguments = @("/p:NoWarn=IL3000%3BCS1591%3BNU1902")

$pandocTempId = [guid]::NewGuid().ToString("N")
$pandocHeaderPath = Join-Path $env:TEMP "lisp-pandoc-dark-header-$pandocTempId.html"
$pandocLinkFilterPath = Join-Path $env:TEMP "lisp-pandoc-link-filter-$pandocTempId.lua"
$pandocPdfLayoutPath = Join-Path $env:TEMP "lisp-pandoc-pdf-layout-$pandocTempId.typ"

try {
	if (-not (Get-Command pandoc -ErrorAction SilentlyContinue)) {
		throw "pandoc was not found in PATH. Install pandoc to enable Markdown to HTML conversion."
	}
	if ($GeneratePdf -and -not (Get-Command typst -ErrorAction SilentlyContinue)) {
		throw "typst was not found in PATH. Install Typst to enable PDF generation."
	}

	@"
<style>
html,
body {
	background: #0f1117;
	color: #e6edf3;
	font-family: "Segoe UI", "Noto Sans", Arial, sans-serif;
	line-height: 1.6;
}

main,
article,
body {
	max-width: 960px;
	margin: 0 auto;
	padding: 1.5rem;
}

a {
	color: #7cc7ff;
}

a:visited {
	color: #b494ff;
}

h1,
h2,
h3,
h4,
h5,
h6 {
	color: #f0f6fc;
}

code,
pre {
	font-family: Consolas, "Cascadia Code", monospace;
	background: #161b22;
	border: 1px solid #30363d;
	border-radius: 6px;
}

code {
	padding: 0.1rem 0.35rem;
}

pre {
	padding: 1rem;
	overflow-x: auto;
}

blockquote {
	border-left: 4px solid #3b82f6;
	margin: 1rem 0;
	padding: 0.25rem 1rem;
	color: #c9d1d9;
	background: #111827;
}

table {
	border-collapse: collapse;
	width: 100%;
}

th,
td {
	border: 1px solid #30363d;
	padding: 0.5rem 0.75rem;
}

th {
	background: #1f2937;
}
</style>
"@ | Set-Content -Path $pandocHeaderPath -Encoding UTF8

@"
local function has_scheme_or_anchor(target)
	return target:match("^[%a][%w+.-]*:") or target:match("^//") or target:match("^#")
end

function Link(el)
	if has_scheme_or_anchor(el.target) then
		return el
	end

	local path, suffix = el.target:match("^([^?#]+)(.*)$")
	if path and path:match("%.md$") then
		el.target = path:gsub("%.md$", ".html") .. suffix
	end

	return el
end
"@ | Set-Content -Path $pandocLinkFilterPath -Encoding UTF8

	if ($GeneratePdf) {
		@'
#set page(
  margin: (x: 0.65in, y: 0.7in),
  header: text(size: 9pt, sys.inputs.at("documentation-file"))
)
'@ | Set-Content -Path $pandocPdfLayoutPath -Encoding UTF8
	}

	foreach ($targetRid in $publishTargets) {
		dotnet publish Lisp.csproj -c Release "/p:PublishProfile=$targetRid" $publishCommonArguments

		$publishDir = Join-Path "publish" $targetRid
		$publishLibDir = Join-Path $publishDir "lib"
		$publishDocDir = Join-Path $publishDir "docs"

		foreach ($directory in @($publishLibDir, $publishDocDir)) {
			if (-not (Test-Path $directory)) {
				New-Item -ItemType Directory -Path $directory | Out-Null
			}
		}

		Copy-Item -Path "*.ss" -Destination $publishDir -Force
		Copy-Item -Path "*.md" -Destination $publishDir -Force
		Copy-Item -Path "lib\*.ss" -Destination $publishLibDir -Force
		Copy-Item -Path "docs\*" -Destination $publishDocDir -Recurse -Force

		$markdownFiles = Get-ChildItem -Path $publishDir -Filter "*.md" -Recurse -File
		foreach ($mdFile in $markdownFiles) {
			$htmlPath = [System.IO.Path]::ChangeExtension($mdFile.FullName, ".html")
			pandoc $mdFile.FullName --standalone --include-in-header=$pandocHeaderPath --lua-filter=$pandocLinkFilterPath --output $htmlPath
			if ($LASTEXITCODE -ne 0) {
				throw "Pandoc failed to generate HTML for '$($mdFile.FullName)' (exit code $LASTEXITCODE)."
			}
			if ($GeneratePdf) {
				$pdfPath = [System.IO.Path]::ChangeExtension($mdFile.FullName, ".pdf")
				pandoc $mdFile.FullName --from=markdown+gfm_auto_identifiers --standalone --pdf-engine=typst --include-before-body=$pandocPdfLayoutPath "--pdf-engine-opt=--input=documentation-file=$($mdFile.Name)" --output $pdfPath
				if ($LASTEXITCODE -ne 0) {
					throw "Pandoc failed to generate PDF for '$($mdFile.FullName)' (exit code $LASTEXITCODE)."
				}
			}
		}
	}

	if (-not $SkipContainer) {
		docker rmi -f "${ContainerImage}:latest" 
		docker rmi -f "${dockerRegistry}/${ContainerImage}:latest"

		dotnet publish Lisp.csproj -c Release --os linux --arch x64 `
			"/t:PublishContainer" `
			"/p:PublishProfile=linux-x64" `
			$publishCommonArguments `
			"/p:PublishContainer=true" `
			"/p:ContainerRepository=$ContainerImage" `
			"/p:ContainerImageTags=latest" `
			"/p:LocalRegistry=Docker"
		Write-Host "Docker image generated: ${ContainerImage}:latest"
		docker tag "${ContainerImage}:latest" "${dockerRegistry}/${ContainerImage}:latest"
        docker push "${dockerRegistry}/${ContainerImage}:latest"

		if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
			throw "docker was not found in PATH. Install Docker to build the Lisp.Web container image."
		}

		docker rmi -f "${WebContainerImage}:latest"
		docker rmi -f "${dockerRegistry}/${WebContainerImage}:latest"
		docker build -f "Lisp.Web/Dockerfile" -t "${WebContainerImage}:latest" .
		docker tag "${WebContainerImage}:latest" "${dockerRegistry}/${WebContainerImage}:latest"
        docker push "${dockerRegistry}/${WebContainerImage}:latest"
		Write-Host "Docker image generated: ${WebContainerImage}:latest"
	}
}
finally {
	if (Test-Path $pandocHeaderPath) {
		Remove-Item -Path $pandocHeaderPath -Force
	}

	if (Test-Path $pandocLinkFilterPath) {
		Remove-Item -Path $pandocLinkFilterPath -Force
	}

	if (Test-Path $pandocPdfLayoutPath) {
		Remove-Item -Path $pandocPdfLayoutPath -Force
	}

	Pop-Location
}
