package com.shammapps.xama.sport

/** Ge'ez club and league names for Tigrinya Sport mode. Canonical English keys stay unchanged. */
object SportNames {
    private val leagues = mapOf(
        "All" to "ኩሉ",
        "Premier League" to "ፕሪሚየር ሊግ",
        "Champions League" to "ቻምፕየንስ ሊግ",
        "La Liga" to "ላ ሊጋ",
        "Serie A" to "ሴሪ ኤ",
        "Bundesliga" to "ቡንደስሊጋ",
        "Ligue 1" to "ሊግ 1",
        "CAF" to "ካፍ",
        "International" to "ዓለምለኻዊ",
    )

    private val clubs = mapOf(
        "1. FC Union Berlin" to "ኡኒዮን በርሊን",
        "AC Milan" to "ኤሲ ሚላን",
        "AEK Athens" to "ኤኢኬ ኣቴንስ",
        "AFC Bournemouth" to "ቦርንማውዝ",
        "AJ Auxerre" to "ኦክሰር",
        "AS Monaco" to "ሞናኮ",
        "AS Roma" to "ሮማ",
        "Al Hilal Omdurman" to "ኣል ሂላል ኦምዱርማን",
        "Alavés" to "ኣላቨስ",
        "Angers" to "ኣንጀር",
        "Arsenal" to "ኣርሰናል",
        "Aston Villa" to "ኣስተን ቪላ",
        "Atalanta" to "ኣታላንታ",
        "Athletic Club" to "ኣትለቲክ ክለብ",
        "Atlético Madrid" to "ኣትለቲኮ ማድሪድ",
        "Barcelona" to "ባርሴሎና",
        "Bayer Leverkusen" to "ባየር ለቨርኩሰን",
        "Bayern Munich" to "ባየርን ሙኒክ",
        "Bodo/Glimt" to "ቦዶ ግሊምት",
        "Bologna" to "ቦሎኛ",
        "Borussia Dortmund" to "ቦሩስያ ዶርትሙንድ",
        "Borussia Mönchengladbach" to "ቦሩስያ ሞንሸንግላድባክ",
        "Brentford" to "ብሬንትፎርድ",
        "Brest" to "ብሬስት",
        "Brighton & Hove Albion" to "ብራይተን",
        "Cagliari" to "ካልያሪ",
        "Celta Vigo" to "ሴልታ ቪጎ",
        "Chelsea" to "ቼልሲ",
        "Club Africain" to "ክለብ ኣፍሪከን",
        "Club Brugge" to "ክለብ ብሩገ",
        "Colombe Sportiv Du Dja Et Lobo" to "ኮሎምብ ስፖርቲፍ",
        "Como" to "ኮሞ",
        "Coventry City" to "ኮቨንትሪ",
        "Crystal Palace" to "ክሪስታል ፓላስ",
        "Deportivo" to "ደፖርቲቮ",
        "Eintracht Frankfurt" to "ኣይንትራክት ፍራንክፉርት",
        "Elche" to "ኤልቼ",
        "Espanyol" to "ኤስፓንዮል",
        "Esperance Sportive de Tunis" to "ኤስፐራንስ ቱኒስ",
        "Everton" to "ኤቨርተን",
        "FC Augsburg" to "ኣውግስቡርግ",
        "FC Cologne" to "ኮሎኝ",
        "FC Nouadhibou" to "ኑዋዲቡ",
        "FC Porto" to "ፖርቶ",
        "Fenerbahce" to "ፈነርባክቼ",
        "Feyenoord Rotterdam" to "ፈየኖርድ",
        "Fiorentina" to "ፊዮረንቲና",
        "Frosinone" to "ፍሮሲኖነ",
        "Fulham" to "ፉልሃም",
        "Galatasaray" to "ጋላታሳራይ",
        "Genoa" to "ጀኖዋ",
        "Getafe" to "ኸታፈ",
        "Hamburg SV" to "ሃምቡርግ",
        "Horoya" to "ሆሮያ",
        "Hull City" to "ሃል ሲቲ",
        "Internazionale" to "ኢንተር",
        "Ipswich Town" to "ኢፕስዊች",
        "Juventus" to "ዩቨንቱስ",
        "LASK Linz" to "ላስክ ሊንዝ",
        "Lazio" to "ላዚዮ",
        "Le Havre AC" to "ለ ሃቭር",
        "Le Mans" to "ለ ማንስ",
        "Lecce" to "ለቸ",
        "Leeds United" to "ሊድስ",
        "Lens" to "ላንስ",
        "Levante" to "ለቫንተ",
        "Lille" to "ሊል",
        "Liverpool" to "ሊቨርፑል",
        "Lorient" to "ሎርያን",
        "Lyon" to "ሊዮን",
        "MC Alger" to "ኤምሲ ኣልጀር",
        "Maghreb As De Fès" to "ማግሪብ ፋስ",
        "Mainz" to "ማይንዝ",
        "Manchester City" to "ማንቸስተር ሲቲ",
        "Manchester United" to "ማንቸስተር ዩናይትድ",
        "Marseille" to "ማርሰይ",
        "Monza" to "ሞንዛ",
        "Málaga" to "ማላጋ",
        "Napoli" to "ናፖሊ",
        "Newcastle United" to "ኒውካስል",
        "Nice" to "ኒስ",
        "Nottingham Forest" to "ኖቲንግሃም ፎረስት",
        "Orlando Pirates" to "ኦርላንዶ ፓይረትስ",
        "Osasuna" to "ኦሳሱና",
        "PSV Eindhoven" to "ፒኤስቪ",
        "Paris FC" to "ፓሪስ ኤፍሲ",
        "Paris Saint-Germain" to "ፓሪስ ሳን-ዤርማን",
        "Parma" to "ፓርማ",
        "Petro de Luanda" to "ፔትሮ ሉዋንዳ",
        "Pyramids FC" to "ፒራሚድስ",
        "RB Leipzig" to "ኣርቢ ላይፕዚግ",
        "RSB Berkane" to "በርካን",
        "Racing Santander" to "ራሲንግ ሳንታንደር",
        "Rayo Vallecano" to "ራዮ ቫየካኖ",
        "Real Betis" to "ሪያል ቤቲስ",
        "Real Madrid" to "ሪያል ማድሪድ",
        "Real Sociedad" to "ሪያል ሶሲዳድ",
        "SC Freiburg" to "ፍራይቡርግ",
        "SC Paderborn 07" to "ፓደርቦርን",
        "SV Elversberg" to "ኤልቨርስበርግ",
        "Sabah FK" to "ሳባህ",
        "Sassuolo" to "ሳሱኦሎ",
        "Schalke 04" to "ሻልኬ",
        "Sevilla" to "ሴቪያ",
        "Shakhtar Donetsk" to "ሻክታር ዶነጽክ",
        "Simba SC" to "ሲምባ",
        "Slavia Prague" to "ስላቪያ ፕራግ",
        "Slovan Bratislava" to "ስሎቫን ብራቲስላቫ",
        "Sporting CP" to "ስፖርቲንግ",
        "Stade Rennais" to "ሬን",
        "Strasbourg" to "ስትራስቡርግ",
        "Sunderland" to "ሳንደርላንድ",
        "TSG Hoffenheim" to "ሆፈንሃይም",
        "Torino" to "ቶሪኖ",
        "Tottenham Hotspur" to "ቶተንሃም",
        "Toulouse" to "ቱሉዝ",
        "Troyes" to "ትሩዋ",
        "Udinese" to "ኡዲነዘ",
        "Valencia" to "ቫለንስያ",
        "Venezia" to "ቬነዚያ",
        "VfB Stuttgart" to "ሽቱትጋርት",
        "Viking FK" to "ቫይኪንግ",
        "Villarreal" to "ቪያሬያል",
        "Werder Bremen" to "ዌርደር ብሬመን",
        "Wiliete SC" to "ዊልየተ",
        "Young Africans" to "ያንግ ኣፍሪካንስ",
        "Zamalek" to "ዛማሌክ",
    )

    private val aliases = mapOf(
        "man city" to "Manchester City",
        "man united" to "Manchester United",
        "man utd" to "Manchester United",
        "spurs" to "Tottenham Hotspur",
        "inter" to "Internazionale",
        "psg" to "Paris Saint-Germain",
        "barca" to "Barcelona",
        "bayern" to "Bayern Munich",
        "palace" to "Crystal Palace",
        "forest" to "Nottingham Forest",
        "wolves" to "Wolverhampton",
    )

    fun league(name: String, tigrinya: Boolean): String {
        if (!tigrinya || name.isBlank()) return name
        return leagues[name] ?: name
    }

    fun club(name: String, tigrinya: Boolean): String {
        if (!tigrinya || name.isBlank()) return name
        val group = Regex("""\s*\((Grp\s+[A-Z])\)\s*$""").find(name)
        val base = if (group != null) name.substring(0, group.range.first).trim() else name.trim()
        val mapped = clubs[base] ?: clubs.entries.firstOrNull { it.key.equals(base, true) }?.value ?: base
        return if (group != null) mapped + " (ጉጅለ " + group.groupValues[1].substringAfter(" ") + ")" else mapped
    }

    fun canonicalClub(name: String): String {
        val trimmed = name.substringBefore(" (").trim()
        aliases[trimmed.lowercase()]?.let { return it }
        clubs.entries.firstOrNull { it.value == trimmed }?.let { return it.key }
        return trimmed
    }

    fun knownClubs(): List<String> = clubs.keys.sortedByDescending { it.length }

    fun searchBlob(english: String): String {
        val clubTi = club(english, true)
        val leagueTi = league(english, true)
        return listOf(english, clubTi, leagueTi).distinct().joinToString(" ")
    }
}
