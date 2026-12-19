# One ZIP namespace for Android and Windows. The same SHA-256 always resolves to the same bytes.
function Write-ContentPacks($zip,$written,$paths,$original,[switch]$OverridesOnly) {
    $files=@()

    foreach($name in $paths.Keys){
        $path=$paths[$name]
        if($original[$name] -cnotmatch '^[0-9A-F]{64}$'){throw "Invalid baseline entry for $name"}
        $digest=(Get-FileHash -LiteralPath $path).Hash
        if($OverridesOnly -and $original[$name] -ceq $digest){continue}
        $size=(Get-Item -LiteralPath $path).Length
        $parts=@()
        if($original[$name] -cne $digest){
            Write-Host "Changed   $name   $size bytes"
            $inputStream=[IO.File]::OpenRead($path)
            try {
                $step=[int][Math]::Ceiling($size/[Math]::Ceiling($size/8MB))
                while($inputStream.Position -lt $size) {
                    $buffer=[byte[]]::new([int][Math]::Min([long]$step,($size-$inputStream.Position)))
                    $read=0
                    while($read -lt $buffer.Length){
                        $n=$inputStream.Read($buffer,$read,$buffer.Length-$read)
                        if($n -eq 0){throw 'Incomplete pack.'}
                        $read+=$n
                    }
                    $id=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($buffer))
                    $parts+=$id
                    if(!$written.ContainsKey($id)){
                        $stream=$zip.CreateEntry("packs/$id.irlpak",'NoCompression').Open()
                        try {$stream.Write($buffer)} finally {$stream.Dispose()}
                        $written[$id]=$true
                    }
                }
            } finally {$inputStream.Dispose()}
            if((Get-FileHash -LiteralPath $path).Hash -cne $digest){throw 'Pack changed while signing.'}
        }
        $files+=[ordered]@{name=$name;sha256=$digest;bytes=$size;parts=$parts}
    }
    $files
}
