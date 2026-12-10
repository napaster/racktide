namespace RackAutoCableFix.Wiring;

public static class LocalAccess
{
    public static bool Allows(string? host,string? origin,string? site,int port) =>
        host==$"127.0.0.1:{port}" && (origin==null||origin==$"http://127.0.0.1:{port}") && (site==null||site is "same-origin" or "none");
    public static string? WebAsset(string path) => path switch
    {
        "/" or "/index.html"=>"index.html",
        "/app.js"=>"app.js",
        "/review.js"=>"review.js",
        "/route-editor.js"=>"route-editor.js",
        "/map-view.js"=>"map-view.js",
        "/workspace.js"=>"workspace.js",
        "/overhead-map.js"=>"overhead-map.js",
        "/style.css"=>"style.css",
        _=>null
    };
    public static string? LocalWebFile(string dataFolder,string path)
    {
        var asset=WebAsset(path);
        if(asset==null||string.IsNullOrWhiteSpace(dataFolder))return null;
        var candidate=Path.Combine(dataFolder,"web",asset);
        return File.Exists(candidate)?candidate:null;
    }
}
