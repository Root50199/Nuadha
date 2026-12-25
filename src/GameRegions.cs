// Reviewed Game-regions.csv. Region IDs and dungeon keys are separate namespaces.
namespace Nuadha;

internal static class GameRegions
{
    internal static readonly Dictionary<uint,bool> Regions = new()
    {
        { 0, false }, // Unknown
        { 1, false }, // Tir Chonaill
        { 2, false }, // Uladh_TirCho_Bank
        { 3, false }, // Uladh_TirCho_ChiefHouse
        { 4, false }, // Uladh_TirCho_Church
        { 5, false }, // Uladh_TirCho_Grocery
        { 6, false }, // Uladh_TirCho_Healer
        { 7, false }, // Uladh_TirCho_Inn
        { 8, false }, // Uladh_TirCho_MiscShop
        { 9, false }, // Uladh_TirCho_School
        { 10, false }, // DungeonProp_Temp
        { 11, false }, // Ciar Dungeon Lobby (Before)
        { 12, false }, // Uladh_Dungeon_Black_Wolfs_Hall2
        { 13, false }, // Alby Dungeon Lobby (Before)
        { 14, false }, // Dunbarton
        { 15, true }, // MonsterRegion
        { 16, false }, // Dugald Aisle / Marketplace_Dugald Aisle
        { 17, false }, // Uladh_Dunbarton_Cloth
        { 18, false }, // Uladh_Dunbarton_School
        { 19, false }, // Uladh_Dunbarton_Healer
        { 20, false }, // Uladh_Dunbarton_Bank
        { 21, false }, // Uladh_Dunbarton_Church
        { 22, false }, // _TestRegion
        { 23, false }, // Cobh
        { 24, false }, // Rabbie Dungeon Lobby (Before)
        { 25, false }, // Math Dungeon Lobby (Before)
        { 26, false }, // Ula_DgnHall_Dunbarton_after
        { 27, false }, // Hard Mode Alby Lobby before
        { 28, false }, // Battle Lobby
        { 29, true }, // Battle Arena
        { 30, false }, // Gairech
        { 31, false }, // Bangor
        { 32, false }, // Barri Dungeon Lobby (Before)
        { 33, false }, // Ula_DgnHall_Bangor_before2
        { 34, false }, // Ula_DgnHall_Bangor_after
        { 35, false }, // Tir Na Nog
        { 36, false }, // Ula_Tirnanog_ChiefHouse
        { 37, false }, // Ula_Tirnanog_Church
        { 38, false }, // Ula_Tirnanog_Grocery
        { 39, false }, // Ula_Tirnanog_Healer
        { 40, false }, // Ula_Tirnanog_Inn
        { 41, false }, // Ula_Tirnanog_MiscShop
        { 42, false }, // Ula_Tirnanog_School
        { 43, false }, // Ula_Tirnanog_Bank
        { 44, false }, // Ula_DgnHall_Tirnanog_before1
        { 45, false }, // Ula_DgnHall_Tirnanog_before2
        { 46, false }, // Ula_DgnHall_Tirnanog_after
        { 47, false }, // South Sidhe Sneachta Field
        { 48, false }, // Field to the North of Sidhe Sneachta / North Sidhe Sneachta Field / Northern Field of Sidhe Sneachta
        { 49, false }, // Fiodh Dungeon Lobby (Before)
        { 50, false }, // Fiodh Dungeon Lobby (After)
        { 51, false }, // Crossroad
        { 52, false }, // Emain Macha / Marketplace_Emain Macha
        { 53, false }, // Marketplace_Sen Mag Plains / Sen Mag Plains
        { 54, false }, // Coill Dungeon Lobby (Before)
        { 55, false }, // Coill Dungeon Lobby (After)
        { 56, false }, // Ceo Island
        { 57, false }, // Ula_Emainmacha_club
        { 58, false }, // Ula_Emainmacha_lookout_1st
        { 59, false }, // Ula_Emainmacha_lookout_2nd
        { 60, false }, // Emain Macha Castle Lobby
        { 61, false }, // Ula_Emainmacha_cathedral
        { 62, false }, // Ula_Emainmacha_bank
        { 63, false }, // Ula_Emainmacha_Rua
        { 64, false }, // Rundal Dungeon Lobby (Before)
        { 65, false }, // Rundal Dungeon Lobby (After)
        { 66, false }, // Emain Macha Castle Meeting Chamber
        { 67, false }, // Emain Macha Castle Meeting Chamber G2
        { 68, false }, // Oid Tobar
        { 69, true }, // Studio_Runda
        { 70, false }, // Osna Sail
        { 71, false }, // Magic School Entrance
        { 72, false }, // Magic School Lecture Hall
        { 73, false }, // Private_Camp_01
        { 74, false }, // Peaca Dungeon Lobby (Before)
        { 75, false }, // Ula_Dgnhall_Peaca_after
        { 76, false }, // Library of Fear
        { 77, true }, // 배틀 이벤트 필드
        { 78, false }, // Ula_DgnHall_Tirnanog_G3_before
        { 79, false }, // Ula_DgnHall_Tirnanog_G3_after
        { 80, false }, // Wedding Lobby
        { 81, false }, // Wedding Hall
        { 82, false }, // Dugald_Aisle_UserHouse
        { 83, false }, // Gairech - The Other World
        { 84, false }, // Bangor - The Other World
        { 85, true }, // Tutorial Dungeon
        { 86, false }, // Dugald_Aisle_UserCastleTest1
        { 87, false }, // Dugald_Aisle_UserCastleTest2
        { 88, false }, // _TestRegion88
        { 89, false }, // Dugald_Aisle_UserHouse_int_01
        { 90, false }, // Dugald_Aisle_UserHouse_int_02
        { 91, false }, // Dugald_Aisle_UserHouse_int_03
        { 92, false }, // Dugald_Aisle_UserCastle_hall
        { 93, false }, // Dugald_Aisle_UserCastle_guildroom
        { 94, false }, // Dugald_Aisle_UserCastle_warehouse
        { 95, false }, // Dugald_Aisle_ModelHouse
        { 96, false }, // Marketplace_Morva Aisle / Morva Aisle
        { 97, true }, // 팔라딘VS다크나이트 아레나
        { 98, false }, // 팔라딘VS다크나이트 아레나로비
        { 99, false }, // 팔라딘VS다크나이트 아레나대기실
        { 100, false }, // Ceann
        { 101, false }, // Port Qilla
        { 102, false }, // Port Qilla Ship Boarding
        { 103, false }, // Ceann Ship Boarding
        { 104, false }, // Iria_SW_ruins_DG_before
        { 105, false }, // Iria_SW_ruins_DG_after
        { 106, true }, // ArenaTest001 / Iria_SW_beginner_DG_before
        { 107, true }, // ArenaTest002
        { 108, false }, // Iria_SE_Desert_01_DG_after
        { 109, false }, // Iria_SE_Desert_01_DG_before
        { 110, false }, // Loginstage_001
        { 111, false }, // Loginstage_002
        { 112, false }, // Loginstage_003
        { 113, false }, // Loginstage_004
        { 114, false }, // Elf Wedding Lobby
        { 115, false }, // Elf Wedding Hall
        { 116, false }, // Loginstage_005
        { 117, false }, // Private_igloo_01
        { 118, false }, // Pasture Field for Tir Chonaill Tutorial
        { 119, false }, // Renes Dragon's cave interior
        { 120, false }, // Hard Mode Alby Lobby after
        { 121, false }, // Hard Mode Ciar Lobby before
        { 122, false }, // Hard Mode Ciar Lobby after
        { 123, false }, // Hard Mode Rundal Lobby  before
        { 124, false }, // Hard Mode Rundal Lobby after
        { 125, false }, // Tin's Tutorial Field
        { 126, true }, // BlockRegion
        { 127, false }, // Loginstage_006
        { 128, false }, // Loginstage_007
        { 129, false }, // Loginstage_008
        { 130, false }, // Loginstage_009
        { 131, false }, // Loginstage_010
        { 132, false }, // Loginstage_011
        { 133, false }, // Loginstage_012
        { 134, false }, // Loginstage_013
        { 135, false }, // Loginstage_014
        { 136, false }, // Uladh_Cobh_bar
        { 137, false }, // Loginstage_015
        { 138, false }, // Loginstage_016
        { 139, false }, // Ula_Emainmacha_dollwalker
        { 140, true }, // DramaIriaS2_Uladh_Cobh_bar_1
        { 141, false }, // Loginstage_017
        { 142, false }, // Loginstage_018
        { 168, true }, // Studio_OidTobar_Hall
        { 172, true }, // Buchanan's Dunbarton Library
        { 200, false }, // Dugald Aisle Residential Area / Marketplace_Dugald Aisle Marketplace
        { 201, false }, // Dugald Aisle Castle / Marketplace_Dugald Aisle Castle
        { 202, false }, // Marketplace_Sen Mag Marketplace / Residential Area
        { 203, false }, // Castle Area / Marketplace_Sen Mag Castle
        { 204, false }, // Dugald Underground Dungeon Lobby (After)
        { 205, false }, // Dugald Underground Dungeon Lobby (Before)
        { 206, false }, // Sen Mag Underground Dungeon Lobby (Before)
        { 207, false }, // Sen Mag Underground Dungeon Lobby (After)
        { 208, true }, // Studio_keep_DG
        { 209, false }, // Housing_CharDummyStage
        { 210, false }, // Giant Wedding Hall
        { 211, false }, // Giant Wedding Lobby
        { 212, false }, // Lobby of the Advancement Test Hall
        { 213, false }, // Advancement Test Hall
        { 214, false }, // Abb Neagh Housing Site / Marketplace_Abb Neagh Marketplace
        { 215, false }, // Ancient Castle of Abb Neagh / Marketplace_Ancient Castle of Abb Neagh
        { 216, false }, // Abb_Neagh_keep_DgnHall_after
        { 217, false }, // Abb_Neagh_keep_DgnHall_before
        { 218, false }, // Soulstream Region
        { 219, false }, // Soul Stream of the Past
        { 220, false }, // Soul Stream
        { 226, false }, // character_stage_night01
        { 227, false }, // character_stage_am01
        { 228, false }, // character_stage_pm01
        { 229, false }, // character_stage_night01_god
        { 230, false }, // character_stage_am01_god
        { 231, false }, // character_stage_pm01_god
        { 300, false }, // Taillteann Main Field
        { 301, false }, // Marketplace_Sliab Cuilin / Sliab Cuilin
        { 302, false }, // Abb Neagh / Marketplace_Abb Neagh
        { 400, false }, // Tara Connection Field
        { 401, false }, // Tara Main Field
        { 402, false }, // Tara SE Connecting Field / Tara SE Connection Field
        { 403, false }, // Tara_RoyalCastleOffice
        { 410, false }, // Tara_Royal Castle_1st Floor
        { 411, false }, // Tara Royal Castle_Gate Hall
        { 412, false }, // Tara Royal Castle_Kitchen Dungeon
        { 413, false }, // Tara Royal Castle Great Hall / Tara Royal Castle_Great Hall
        { 414, false }, // Tara Royal Castle_Guild Hall
        { 415, false }, // Tara Royal Castle_Lords Room01
        { 416, false }, // Tara Royal Castle_Lords Room02
        { 417, false }, // Tara Royal Castle_Royal Library
        { 418, true }, // Tara Royal Underground Waterway Path
        { 419, true }, // Tara Royal Underground Waterway Entrance
        { 420, true }, // Studio_Tara_gatehall
        { 421, false }, // Tara_Pontiff's Court
        { 422, false }, // Tara_church_confessional
        { 427, true }, // Studio_Tara_library
        { 428, true }, // Tara Jousting Arena
        { 429, false }, // Tara_healer
        { 430, false }, // Tara_cloth
        { 431, false }, // Tara_bank
        { 432, false }, // Tara_alchemist
        { 433, false }, // Tara_misc
        { 434, false }, // Tara_magic
        { 435, false }, // Tara_weapon
        { 436, true }, // Shakespere_room
        { 437, false }, // Tara Main Field / Tara Royal Castle
        { 438, true }, // Tara Main Field
        { 500, true }, // Falias Main Field
        { 501, false }, // Avon Main Field
        { 502, true }, // Avon_stage_hamlet
        { 503, true }, // Avon_stage_Juliette
        { 504, true }, // Old Avon
        { 505, false }, // Bella_Vally_cutscene
        { 600, false }, // 네코지마 섬
        { 601, false }, // JP_Nekojima_dungeon_hall_after
        { 602, true }, // Studio_JP_Nekojima_dungeon_bossroom
        { 603, true }, // Studio_JP_Nekojima_dungeon_entrance
        { 604, false }, // Doki Doki Island
        { 701, false }, // Farm_A
        { 800, false }, // Farm_TestA
        { 801, false }, // Farm_TestB
        { 802, false }, // Farm_TestC
        { 803, false }, // Farm_TestD
        { 804, false }, // Farm_TestE
        { 805, false }, // Farm_Desert_8
        { 806, false }, // Farm_Desert_16
        { 807, false }, // Farm_Desert_24
        { 808, false }, // Farm_Desert_32
        { 809, false }, // Farm_Desert_48
        { 810, false }, // Farm_Desert_64
        { 811, false }, // Farm_Grassland_8
        { 812, false }, // Farm_Grassland_16
        { 813, false }, // Farm_Grassland_24
        { 814, false }, // Farm_Grassland_32
        { 815, false }, // Farm_Grassland_48
        { 816, false }, // Farm_Grassland_64
        { 817, false }, // Farm_snowyfields_8
        { 818, false }, // Farm_snowyfields_16
        { 819, false }, // Farm_snowyfields_24
        { 820, false }, // Farm_snowyfields_32
        { 821, false }, // Farm_snowyfields_48
        { 822, false }, // Farm_snowyfields_64
        { 823, true }, // Studio_Farm_Desert_8
        { 824, true }, // Studio_Farm_Desert_16
        { 825, true }, // Studio_Farm_Grassland_8
        { 826, true }, // Studio_Farm_Grassland_16
        { 827, true }, // Studio_Farm_snowfield_8
        { 828, true }, // Studio_Farm_snowfield_16
        { 829, false }, // Farm_Deaert_48_02
        { 830, true }, // Outlaw's Homestead
        { 831, false }, // Farm_Grassland_48_vacationland
        { 832, false }, // Farm_snowyfields_48_02
        { 833, false }, // Farm_Desert_48_00
        { 834, false }, // Farm_Grassland_48_00
        { 835, false }, // Farm_snowyfields_48_00
        { 836, false }, // Farm_snowyfields_54
        { 837, false }, // Farm_snowyfields_60
        { 838, false }, // Farm_snowyfields_66
        { 839, false }, // Farm_Grassland_54
        { 840, false }, // Farm_Grassland_60
        { 841, false }, // Farm_Grassland_66
        { 842, false }, // Farm_Desert_54
        { 843, false }, // Farm_Desert_60
        { 844, false }, // Farm_Desert_66
        { 900, true }, // Studio_Alby
        { 901, true }, // Studio_Ciar
        { 902, true }, // Studio_Math
        { 903, true }, // Studio_Rabbie
        { 904, true }, // Studio_Barri
        { 905, true }, // Studio_TirnanogDG
        { 906, true }, // Studio_Alby_Lobby_After
        { 907, true }, // Studio_Math_Lobby_After
        { 908, true }, // Studio_TirnanogDG_Lobby_After
        { 909, true }, // Studio_Fiodhe
        { 910, true }, // Studio_Barri_Lobby_after
        { 911, true }, // Studio_Coill
        { 912, true }, // Studio_Pala_training
        { 913, true }, // Studio_Coill_blackregion
        { 914, true }, // Studio_Peaca
        { 915, true }, // Studio_Dunbarton_School_LectureRoom
        { 916, true }, // Studio_Tirnanog_G3_DG
        { 917, true }, // Studio_Iria_SW_ruins_DG
        { 918, true }, // Studio_Iria_SE_Desert_01_DG
        { 919, true }, // Studio_Iria_NW_glacier01_DG_bossroom
        { 920, true }, // Studio_Iria_NW_glacier01_DG_bossroom_Nomirror
        { 921, true }, // Studio_Alby_higher
        { 922, true }, // Studio_Iria_C_field_waterfall_01
        { 923, true }, // Studio_Alby_exitroom
        { 924, true }, // Studio_Iria_SE_Desert_01_DG_stair_down
        { 925, true }, // Studio_Iria_SE_Desert_01_DG_after
        { 926, true }, // Rabbie Phantasm Dungeon_Floor1
        { 927, true }, // Studio_Iria_SE_Desert_01_DG_stair_down_02
        { 928, true }, // Studio_Iria_NN_field_lavafall_01
        { 929, true }, // Studio_hardmode_Alby
        { 930, true }, // Studio_hardmode_Ciar
        { 931, true }, // Studio_hardmode_Runda
        { 932, true }, // Studio_hardmode_Alby_arachne
        { 933, true }, // Studio_Iria_SE_Desert_01_DG_bossroom_01
        { 934, true }, // Studio_Iria_SW_ruins_DG_after / Studio_Iria_SW_ruins_DG_after_01
        { 935, true }, // Studio_Iria_SW_ruins_DG_after_00
        { 936, true }, // Tara Connection Field
        { 937, true }, // Studio_Tara_N_Field_02
        { 938, true }, // Rabbie Phantasm Dungeon_Floor2
        { 994, true }, // Studio_Peaca_G12
        { 1000, false }, // Nao Stage
        { 1001, false }, // 크리스마스이벤트필드
        { 1002, true }, // G1_GoddessStage
        { 1003, false }, // Moonscape
        { 1004, true }, // Beginner's Tutorial
        { 1005, true }, // 이벤트 아레나
        { 1006, false }, // 이벤트 아레나 로비1
        { 1007, false }, // 이벤트 아레나 로비2
        { 1008, false }, // Giant Sandworm Habitat
        { 1009, true }, // Desert Dragon Habitat
        { 1010, true }, // Prairie Dragon Habitat
        { 1011, true }, // 임프의 꿈 이벤트
        { 1102, true }, // Sen Mag Plains - Guild Battle
        { 2998, false }, // Sea to Erinn
        { 2999, false }, // Sea to Iria
        { 3000, false }, // 이리아_라노_테스트
        { 3001, false }, // Iria Rano Region / Rano District of Iria / Rano, Iria
        { 3002, false }, // Deep Sea Fisherboat in South Iria
        { 3003, false }, // Iria_to_fishingboat
        { 3004, false }, // fishingboat_to_Iria
        { 3005, false }, // Iria_Ocean_drifting
        { 3006, false }, // Iria_drifting_beach
        { 3010, true }, // Studio_Iria_drifting_beach
        { 3011, false }, // Iria River Test
        { 3100, false }, // Connous, Iria / Iria Connous / Iria Connous Region
        { 3101, false }, // Connous Underground Ant Cave
        { 3102, false }, // Elf Tutorial
        { 3103, false }, // Connous Arena Lobby
        { 3104, true }, // Connous Arena
        { 3105, true }, // Connous Monster Raid
        { 3106, true }, // Iria_SE_Portia_room / monster_Area
        { 3107, false }, // Connous Mine
        { 3108, false }, // Shyllien Mine_Outskirts 1 District
        { 3109, false }, // Shyllien Mine_Outskirts 2 District
        { 3110, false }, // Iria_SE_chiefhouse
        { 3111, true }, // Studio_Coill_RE
        { 3112, true }, // Studio_Peaca_RE
        { 3113, true }, // Studio_Peaca_RE01
        { 3114, true }, // Studio_Coil_RE_01
        { 3115, false }, // Iria_SE_Desert_Treasure_01
        { 3116, true }, // dg_halloween_alley_01
        { 3117, true }, // dg_halloween_lobby_01
        { 3118, true }, // dg_halloween_lobby_02
        { 3119, false }, // Uladh_Cobh_bar_C01
        { 3120, false }, // scene_DramaIriaS2_stair_01
        { 3121, false }, // Uladh_Cobh_bar_C02
        { 3122, true }, // dg_Hideandseek_room
        { 3123, false }, // scene_building_emain_stage_Night
        { 3124, true }, // DramaIriaS2_nightmare_alley01
        { 3125, false }, // scene_DramaIriaS2_Nemeton_field
        { 3126, true }, // DramaIriaS2_cuberoom_01
        { 3127, false }, // Nemeton_Dian's Chambers
        { 3128, false }, // Nemeton_Lobby 1F / Nemeton_Lobby 2F / Nemeton_Lobby 2F_Jail
        { 3129, false }, // Nemeton_Passage
        { 3130, false }, // scene_DramaIriaS2_Nemeton_library01
        { 3131, false }, // Nemeton_Top floor altar
        { 3132, false }, // Iria Sky_preboss altar
        { 3133, true }, // CookieDungeon
        { 3134, true }, // dg_haunted_house01
        { 3200, false }, // Iria Physis / Iria Physis Region / Physis, Iria
        { 3201, false }, // Iria Tunnel south
        { 3202, false }, // Iria Tunnel north
        { 3203, false }, // Iria Tunnel midpoint
        { 3204, false }, // Giant Tutorial
        { 3205, false }, // Iria SW Nubes
        { 3206, false }, // Hillwen Mine_Interior
        { 3207, false }, // Physis Mine
        { 3208, true }, // Studio_Iria_SW_ruins_DG_02
        { 3209, true }, // Studio_Iria_SW_ruins_DG_03
        { 3210, true }, // Iria_SW_woodruins_DG_alley
        { 3211, false }, // Iria_SW_ruins_DG_after_02
        { 3212, false }, // Hillwen Mine_B2
        { 3213, false }, // Hillwen Mine_B3
        { 3215, false }, // Iria_NW_chiefhouse
        { 3300, false }, // Courcle District of Iria / Iria Courcle Area / Iria Courcle Region
        { 3400, false }, // Iria Zardine Area / Iria Zardine Region / Iria Zardine region
        { 4000, false }, // Belvast Sea Route
        { 4001, false }, // Belvast Sea Route
        { 4002, false }, // Belfast_sea_03
        { 4003, false }, // Belfast_sea_04
        { 4004, false }, // Belfast_sea_05
        { 4005, false }, // Commonwealth of Belvast
        { 4006, false }, // Cobh-Belvast Ocean Route
        { 4007, false }, // Belvast-Cobh Ocean Route
        { 4008, false }, // Belfast_human_cutscene
        { 4009, false }, // Befast_courthouse
        { 4010, false }, // Uladh_Cobh_to_Belfast
        { 4011, false }, // Uladh_Cobh_to_Kela
        { 4012, false }, // Belvast Sea Route
        { 4013, false }, // Uladh_Belfast_to_Cobh
        { 4014, false }, // Scathach Beach
        { 4015, false }, // Scathach Caverns
        { 4016, false }, // Tory Ravine
        { 4017, true }, // Night Hag's Hideout
        { 4018, true }, // PDG_dungeon_A
        { 4019, true }, // PDG_dungeon_B
        { 4020, false }, // Mag Mell Dungeon Lobby
        { 4021, false }, // Tor Mor
        { 4022, true }, // NTD_dungeon
        { 4023, false }, // Tower_Of_Challenges_Lobby
        { 4024, true }, // Tower_Of_Challenges_Lv1
        { 4025, true }, // Tower_Of_Challenges_Lv2
        { 4026, true }, // Tower_Of_Challenges_Lv3
        { 4027, true }, // Tower_Of_Challenges_Lv4
        { 4028, true }, // Tower_Of_Challenges_Lv5
        { 4029, true }, // Tower_Of_Challenges_Lv6
        { 4030, false }, // Ula_Ceann_to_Sella
        { 4031, false }, // Ula_Ceann_to_Connous
        { 4032, false }, // Ceann_to_Sella
        { 4033, false }, // Sella_to_Ceann
        { 4034, false }, // Ceann_to_Connous
        { 4035, false }, // Connous_to_Ceann
        { 4036, false }, // Iria_Sella_to_Ceann
        { 4037, false }, // Iria_Connous_to_Ceann
        { 4038, false }, // Tara Royal Castle_Fl. 2_Noble Room 01
        { 4039, true }, // dg_halloween2022
        { 4040, true }, // dg_halloween2022_room
        { 4041, true }, // dg_halloween2022_deact
        { 4042, false }, // Sliab Mis
        { 4043, true }, // Glenn Bearna Dungeon_Day
        { 4044, true }, // Glenn Bearna Dungeon_Night
        { 4045, true }, // Glenn Bearna Dungeon_Boss Room_Day
        { 4046, true }, // Glenn Bearna Dungeon_Boss Room_Night
        { 4047, true }, // Glenn Bearna Dungeon_Hidden Room
        { 4048, false }, // Doki Doki Island
        { 4049, true }, // Guild_Mission_Life_1
        { 4050, true }, // Sen Mag Plains_Mag Tuireadh
        { 4051, false }, // Astrologer_Stellar Citadel
        { 4052, false }, // Library of Secrets
        { 4053, false }, // Private_Island_152
        { 4054, true }, // The Fir Bolgs' Last Refuge
        { 4055, false }, // East Wind Camp
        { 4056, false }, // Dicegame_boardgame01
        { 4057, false }, // Cat Village
        { 4058, false }, // Astrology
        { 4060, false }, // Unknown
        { 4061, false }, // Murias
        { 4062, true }, // Murias
        { 4063, true }, // Murias
        { 4064, true }, // Murias
        { 4065, false }, // Caretaker's Manor
        { 4066, false }, // Gorias
        { 4067, false }, // Devastated Dunbarton
        { 4068, false }, // Taillteann_NewFarm
        { 4069, false }, // Gorias
        { 5000, false }, // Region_test
        { 5001, true }, // Region_zelda
        { 5002, false }, // 테스트용 필드
        { 5003, false }, // 던전2.0 테스트용 필드
        { 5004, false }, // dg_Albantraning_lobby
        { 5005, true }, // dg_Albantraning_stage
        { 5006, false }, // dg_Albantraing_lobby01
        { 5007, false }, // Mafia_room
        { 5008, false }, // fta_boardgame01
        { 5009, false }, // Avalon Gate
        { 5010, true }, // Tutorial Zone
        { 5011, true }, // Samhain_room01
        { 5012, true }, // Samhain_banquethall01
        { 5013, true }, // Samhain_alley01
        { 5014, true }, // Samhain_Ceann_Hobor01
        { 5015, true }, // Samhain_onboard01
        { 5016, false }, // Region_test02
        { 5017, false }, // Festia
        { 5018, false }, // Outskirts of Avalon
        { 5019, true }, // Sidhe Finnachaid_Floor 1
        { 5020, true }, // Sidhe Finnachaid_Floor 2
        { 5021, true }, // Sidhe Finnachaid_Floor 3
        { 5022, false }, // Avalon
        { 5023, false }, // Sanctum
        { 5024, true }, // Sidhe Finnachaid
        { 5030, true }, // Sen Mag Plains
        { 5031, true }, // Sen_Mag_GuildWar_npc_stage
        { 5033, true }, // GD1_senmag01
        { 5036, true }, // Secret Moonlight Hideout
        { 5037, false }, // Scuabtuinne
        { 5038, false }, // Scuabtuinne
        { 5040, false }, // Storybook Tir Chonaill
        { 5041, false }, // Uladh_TirCho_Bank_15th_event
        { 5042, false }, // Uladh_TirCho_Grocery_15th_event
        { 5043, false }, // Uladh_TirCho_MiscShop_15th_event
        { 5044, false }, // Uladh_TirCho_ChiefHouse_15th_event
        { 5045, false }, // Uladh_TirCho_Healer_15th_event
        { 5046, false }, // Uladh_TirCho_Inn_15th_event
        { 5047, false }, // Uladh_TirCho_Church_15th_event
        { 5048, false }, // Uladh_TirCho_School_15th_event
        { 5049, false }, // Uladh_Dungeon_Alby_Lobby_15th_event
        { 5050, false }, // Uladh_Dungeon_Ciar_Lobby_15th_event
        { 5051, true }, // dg_halloween2020
        { 5052, false }, // Farm_Desert_74
        { 5053, false }, // Farm_Desert_82
        { 5054, false }, // Farm_Desert_90
        { 5055, false }, // Farm_snowyfields_74
        { 5056, false }, // Farm_snowyfields_82
        { 5057, false }, // Farm_snowyfields_90
        { 5058, false }, // Farm_Grassland_74
        { 5059, false }, // Farm_Grassland_82
        { 5060, false }, // Farm_Grassland_90
        { 8088, false }, // Unknown
        { 9000, false }, // Glacier Dungeon lobby after
        { 9001, false }, // Glacier Dungeon lobby before
        { 45000, false }, // Longa Ruins Lobby (Before)
        { 45001, false }, // Maiz Ruins Lobby (Before)
        { 45002, false }, // Karu Forest Ruins Lobby (Before)
        { 60200, false }, // _TestRegion99
        { 60201, false }, // Test01
        { 60202, false }, // Test02
        { 60203, false }, // Cuilin Castle Area / Marketplace_Cuiln Castle
        { 60204, false }, // Cuilin Housing Site / Marketplace_Cuilin Marketplace
        { 60205, false }, // Tara_keep_DgnHall_after
        { 60206, false }, // Tara_keep_DgnHall_before
        { 60207, false }, // Orient_main_field
        { 60208, false }, // Belfast_test_01 / village_a
        { 60209, false }, // Beautyshop
        { 60211, false }, // VIP_Beautyshop
        { 60212, false }, // VIP_Beautyshop02
        { 60213, false }, // UserHouse_hallway01
        { 60214, false }, // UserHouse_hallway02
        { 60215, false }, // UserHouse_RenewalRoom
        { 60216, false }, // Tech Duinn Entrance
        { 60217, true }, // Ruins of Doubhca
        { 9999102, false }, // Unresolved link
        { 99994005, false }, // Unresolved link
    };

    internal static readonly HashSet<string> DungeonKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "TirCho_Alby_Dungeon_renewal2021",
        "TirCho_Alby_Low_Dungeon_renewal2021",
        "TirCho_Alby_Middle_Dungeon_renewal2021",
        "TirCho_Alby_High_Dungeon_renewal2021",
        "TirCho_Alby_Veteran_Dungeon",
        "TirCho_Alby_Shininggem_Dungeon",
        "TirCho_Ciar_Dungeon_Renewal2021",
        "TirCho_Ciar_Low_Dungeon_Renewal2021",
        "TirCho_Ciar_Middle_Dungeon_Renewal2021",
        "TirCho_Ciar_High_Dungeon_Renewal2021",
        "TirCho_Ciar_Veteran_Dungeon",
        "TirCho_Ciar_BossRush_Dungeon",
        "Dunbarton_Math_Dungeon_Renewal2021",
        "Dunbarton_Math_Low_Dungeon_Renewal2021",
        "Dunbarton_Math_Middle_Dungeon_Renewal2021",
        "Dunbarton_Math_High_Dungeon_Renewal2021",
        "Dunbarton_Math_Veteran_Dungeon",
        "Dunbarton_Math_Music_Dungeon",
        "Dunbarton_Rabbie_Dungeon_Renewal2021",
        "Dunbarton_Rabbie_Low_Dungeon_Renewal2021",
        "Dunbarton_Rabbie_Middle_Dungeon_Renewal2021",
        "Dunbarton_Rabbie_High_Dungeon_Renewal2021",
        "Dunbarton_Rabbie_Veteran_Dungeon",
        "750003",
        "Bangor_Barri_Dungeon_Renewal2021",
        "Bangor_Barri_Low_Dungeon_Renewal2021",
        "Bangor_Barri_Middle_Dungeon_Renewal2021",
        "Bangor_Barri_High_Dungeon_Renewal2021",
        "Bangor_Barri_Veteran_Dungeon",
        "Emain_Coill_Dungeon_Renewal2021",
        "Emain_Coill_Low_Dungeon_Renewal2021",
        "Emain_Coill_Middle_Dungeon_Renewal2021",
        "Emain_Coill_Veteran_Dungeon",
        "750001",
        "Gairech_Fiodh_Dungeon_Renewal2021",
        "Gairech_Fiodh_Middle_Dungeon_Renewal2021",
        "Gairech_Fiodh_High_Dungeon_Renewal2021",
        "Gairech_Fiodh_Veteran_Dungeon",
        "Emain_Runda_Dungeon_Renewal2021",
        "Emain_Runda_Low_Dungeon_Renewal2021",
        "Emain_Runda_Middle_Siren_Dungeon",
        "Emain_Runda_High_Dungeon_Renewal2021",
        "Emain_Runda_Veteran_Dungeon",
        "Emain_Runda_BossRush_Dungeon",
        "Senmag_Peaca_Dungeon_Renewal2021",
        "Senmag_Peaca_Low_Dungeon_Renewal2021",
        "Senmag_Peaca_Middle_Dungeon_Renewal2021",
        "Senmag_Peaca_Veteran_Dungeon",
        "750002",
        "TirCho_Alby_High_Hardmode_Dungeon_Renewal2021",
        "TirCho_Ciar_High_Hardmode_Dungeon_Renewal2021",
        "Emain_Runda_High_Hardmode_Dungeon_Renewal2021",
        "Emain_Runda_Middle_Hardmode_Siren_Dungeon",
        "700008",
        "700014",
        "700011",
        "700012",
        "700003",
        "700016",
        "700015",
        "700004",
        "700013",
        "700005",
        "700002",
        "700009",
        "700006",
        "700007",
        "700001",
        "700010",
        "701007",
        "701017",
        "701021",
        "701003",
        "701004",
        "701005",
        "701009",
        "701022",
        "701008",
        "701013",
        "701001",
        "701010",
        "701011",
        "721003",
        "721002",
        "721005",
        "721001",
        "721004",
        "711001",
        "711002",
        "711003",
        "711006",
        "711009",
        "712000",
        "713000",
        "713001",
        "713002",
        "714000",
        "714001",
        "714002",
        "714003",
        "715500",
        "716000",
        "717000",
        "720007",
        "720009",
        "720008",
        "720004",
        "720010",
        "720011",
        "720012",
        "720013",
        "720014",
        "720015",
        "720016",
        "720017",
        "720018",
        "750006",
        "750005",
        "750007",
        "750008",
        "750009",
        "750010",
        "781505",
        "781506",
        "781503",
        "781501",
        "781500",
        "781504",
        "781502",
        "715201",
        "715202",
        "715203",
        "715204",
        "715205",
        "715206",
        "710002",
        "710003",
        "710004",
        "710005",
        "710006",
        "710007",
        "710008",
        "710009",
        "711004",
        "718000",
        "715000",
        "TirCho_Alby_Dungeon",
        "TirCho_Alby_FountainTest_high_Dungeon",
        "TirCho_Alby_Low_Dungeon",
        "TirCho_Alby_Dungeon_PartyQuest",
        "TirCho_Alby_Middle1_Dungeon",
        "TirCho_Alby_Middle2_Dungeon",
        "TirCho_Alby_Middle4_Dungeon",
        "TirCho_Ciar_Dungeon",
        "TirCho_Ciar_Dungeon_PartyQuest",
        "TirCho_Ciar_Low_Dungeon",
        "TirCho_Ciar_Mid_1_Dungeon",
        "TirCho_Ciar_Mid_2_Dungeon",
        "TirCho_Ciar_Mid_4_Dungeon",
        "Dunbarton_Rabbie_Dungeon",
        "Dunbarton_Rabbie_Low_Dungeon",
        "Dunbarton_Math_Dungeon",
        "Dunbarton_Math_Low_Dungeon",
        "Dunbarton_Math_High_2_Dungeon",
        "Dunbarton_Math_High_3_Dungeon",
        "Dunbarton_Math_High_Dungeon",
        "Gairech_Fiodh_Dungeon",
        "Gairech_Fiodh_Middle1_Dungeon",
        "Gairech_Fiodh_Middle2_Dungeon",
        "Gairech_Fiodh_Middle4_Dungeon",
        "Bangor_Barri_Dungeon",
        "Bangor_Barri_Fossil_Ego_Dungeon",
        "Bangor_Barri_Low_Dungeon",
        "Emain_Coill_Dungeon",
        "Emain_Runda_Dungeon",
        "Emain_Runda_Low_Dungeon",
        "Emain_Runda_Mid_Siren_Dungeon",
        "Emain_Runda_High_2_Dungeon",
        "Emain_Runda_High_3_Dungeon",
        "Emain_Runda_High_Dungeon",
        "Bangor_Una_Dungeon",
        "Senmag_Peaca_Dungeon",
        "Tirnanog_Dungeon",
        "Danu_Dungeon",
        "G1RP_05_TirCho_Alby_Dungeon",
        "G1_10_Bangor_Barri_Dungeon",
        "G1RP_15_Dunbarton_Rabbie_Dungeon",
        "G1RP_18_Dunbarton_Math_Dungeon",
        "G1_21_TirCho_Ciar_Dungeon",
        "G1_21_TirCho_Ciar_Dungeon_C1",
        "G1RP_25_Dunbarton_Rabbie_Dungeon",
        "G1_30_Bangor_Barri_Dungeon",
        "G1RP_31_Dunbarton_Math_Dungeon",
        "G1_37_Green_Tirnanog_Dungeon",
        "G1_37_Blue_Tirnanog_Dungeon",
        "G1_37_Red_Tirnanog_Dungeon",
        "G1_37_Silver_Tirnanog_Dungeon",
        "G1_37_Black_Tirnanog_Dungeon",
        "G1_39_Tirnanog_Dungeon",
        "G1_39_Tirnanog_Dungeon_Again",
        "RP_Ranald_Dunbarton_Rabbie_Dungeon",
        "RP_Tracy_TirCho_Ciar_Dungeon",
        "RP_Trefor_TirCho_Alby_Dungeon",
        "RP_Trefor_TirCho_Alby_Dungeon2",
        "RP_LassarDilys_TirCho_Alby_Dungeon",
        "RP_NerysManus_Dunbarton_Math_Dungeon_1",
        "RP_NerysManus_Dunbarton_Math_Dungeon_2",
        "RP_NerysManus_Dunbarton_Math_Dungeon_3",
        "RP_Monster_GiantSpider",
        "RP_Monster_Chicken",
        "Math_Dungeon_Herb_test",
        "G2_08_Dunbarton_Math_Dungeon",
        "G2_11_Gairech_Fiodh_Dungeon",
        "G2RP_18_Emain_Coill_Dungeon",
        "G2_24_Bangor_Barri_Dungeon",
        "G2RP_28_TirCho_Ciar_Dungeon",
        "G2_37_Bangor_Barri_Dungeon",
        "G2_37_Bangor_Barri_Dungeon_gfMainStream2012Part1",
        "G2_04_Bangor_Barri_Dungeon",
        "Template_Dungeon",
        "TirCho_Alby_DeadEnd_DropTest_Dungeon",
        "TirCho_Alby_DropTest_Dungeon",
        "TirCho_Alby_Ninja_1_Dungeon",
        "TirCho_Alby_Ninja_2_Dungeon",
        "TirCho_Albypcbang_Dungeon",
        "TirCho_Alby_Whiteday_Dungeon",
        "TirCho_Alby_Dungeon_Recover",
        "TirCho_Alby_HerbTest_Dungeon",
        "TirCho_Alby_DungeonNPCTest_Dungeon",
        "TirCho_Alby_Beginner_1_Dungeon",
        "TirCho_Alby_Magic_Bean_Dungeon",
        "TirCho_Alby_Middle_1_Dungeon",
        "TirCho_Alby_Middle_2_Dungeon",
        "TirCho_Alby_Middle_4_Dungeon",
        "TirCho_Alby_High_1_Dungeon",
        "TirCho_Albypcbang_High_Dungeon",
        "TirCho_Alby_High_3_Dungeon",
        "TirCho_Alby_High_Dungeon",
        "TirCho_Alby_Japan_Event_Dungeon",
        "TirCho_Alby_Dungeon_Tutorial_Ranald",
        "TirCho_Alby_Dungeon_Tutorial_Malcolm",
        "TirCho_Alby_Dungeon_Tutorial_2010_Malcolm",
        "TirCho_Alby_Dungeon_Tutorial_2010_rescuekid",
        "TirCho_Alby_Dungeon_Tutorial_2025_Jumping",
        "TirCho_Alby_Hardmode_Dungeon",
        "TirCho_Alby_Low_Hardmode_Dungeon",
        "TirCho_Alby_Middle_Hardmode_Dungeon",
        "TirCho_Alby_High_Hardmode_Dungeon",
        "TirCho_Alby_Golden_Rat_Dungeon",
        "TirCho_Alby_G13_FirstFolio",
        "TirCho_Alby_G13_FirstFolio_Mid",
        "TirCho_Alby_G13_FirstFolio_High",
        "TirCho_Alby_G15_Contract_of_Shylock",
        "TirCho_Alby_G15_Contract_of_Shylock_Mid",
        "TirCho_Alby_G15_Contract_of_Shylock_High",
        "TirCho_Alby_G15_Price_Of_Love",
        "TirCho_Alby_G15_Price_Of_Love_Mid",
        "TirCho_Alby_G15_Price_Of_Love_Mid_renewal",
        "TirCho_Alby_G15_Price_Of_Love_High",
        "SAO_TirCho_Alby_1",
        "SAO_TirCho_Alby_2",
        "SAO_TirCho_Alby_3",
        "SAO_TirCho_Alby_4",
        "SAO_TirCho_Alby_5",
        "TirCho_Alby_Constellation_Dungeon",
        "TirCho_Alby_Dungeon_Renewal2016",
        "TirCho_Alby_Low_Dungeon_Renewal2016",
        "TirCho_Alby_Middle_Dungeon_Renewal2016",
        "TirCho_Alby_High_Dungeon_Renewal2016",
        "TirCho_Alby_Hardmode_Dungeon_Renewal2016",
        "TirCho_Alby_Low_Essential_Quset_Dungeon",
        "TirCho_Alby_Middle_Essential_Quset_Dungeon",
        "TirCho_Alby_Retro_Dungeon",
        "TirCho_Ciar_DeadEnd_AnnounceTest_Dungeon",
        "G14S5_Rebalance_TirCho_Ciar_G13_Easy_Dungeon",
        "G14S5_Rebalance_TirCho_Ciar_G13_Mid_Dungeon",
        "G14S5_Rebalance_TirCho_Ciar_G13_High_Dungeon",
        "TirCho_Ciar_G13_Easy_Dungeon",
        "TirCho_Ciar_G13_Mid_Dungeon",
        "TirCho_Ciar_G13_High_Dungeon",
        "TirCho_Ciar_Goro_Dungeon",
        "TirCho_Ciar_Beginner_1_Dungeon",
        "TirCho_Ciar_pet_china_Dungeon",
        "TirCho_Ciar_Japan_Event_Dungeon_1",
        "TirCho_Ciar_Japan_Event_Dungeon_2",
        "TirCho_Ciar_Dungeon_Recover",
        "TirCho_Ciar_Dungeon_Recover_easy",
        "G3_DarkKnight_Ciar_Dungeon",
        "G3_DarkKnight_Ciar_Dungeon_g2jump_or_g3jump",
        "G3_DarkKnight_Ciar_Dungeon_g2jump_and_g3jump",
        "TirCho_Ciar_Dungeon_Elatha_RP",
        "TirCho_Ciar_Dungeon_Elatha_RP_renewal",
        "TirCho_Ciar_Dungeon_WindBreaker",
        "TirCho_Ciar_Middle_1_Dungeon",
        "TirCho_Ciar_Middle_2_Dungeon",
        "TirCho_Ciar_Middle_4_Dungeon",
        "TirCho_Ciar_High_2_Dungeon",
        "TirCho_Ciarpcbang_High_Dungeon",
        "TirCho_Ciar_High_3_Dungeon",
        "TirCho_Ciar_High_Dungeon",
        "TirCho_Ciar_Hardmode_Dungeon",
        "TirCho_Ciar_Low_Hardmode_Dungeon",
        "TirCho_Ciar_Middle_Hardmode_Dungeon",
        "TirCho_Ciar_High_Hardmode_Dungeon",
        "TirCho_Ciar_Low_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_Middle_1_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_Middle_2_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_Middle_4_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_High_2_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_High_3_Dungeon_2012_SizeRenewal",
        "TirCho_Ciar_Middle_G11_Dungeon",
        "TirCho_Ciar_Middle_G11_Dungeon_renewal",
        "TirCho_Ciar_High_G11_Dungeon",
        "TirCho_Ciar_Constellation_Dungeon",
        "TirCho_Ciar_Dungeon_Renewal2016",
        "TirCho_Ciar_Low_Dungeon_Renewal2016",
        "TirCho_Ciar_Middle_Dungeon_Renewal2016",
        "TirCho_Ciar_High_Dungeon_Renewal2016",
        "TirCho_Ciar_Hardmode_Dungeon_Renewal2016",
        "TirCho_Ciar_Low_Essential_Quset_Dungeon",
        "TirCho_Ciar_Middle_Essential_Quset_Dungeon",
        "TirCho_Ciar_Retro_Dungeon",
        "Dunbarton_Rabbie_Four_Leaf_Clover_Dungeon",
        "Dunbarton_Rabbie_Magic_Cacao_Bean_Dungeon",
        "Dunbarton_Rabbie_Golden_Rat_Dungeon",
        "Dunbarton_Rabbie_Dungeon_Recover",
        "Dunbarton_Rabbie_Dungeon_Recover_easy",
        "Dunbarton_Rabbie_Dungeon_Recover_easy_Re2020",
        "G3_DarkKnight_Rabbie_Dungeon",
        "G3_DarkKnight_Rabbie_Dungeon_g2jump_or_g3jump",
        "G3_DarkKnight_Rabbie_Dungeon_g2jump_and_g3jump",
        "Dunbarton_Rabbiepcbang_Low_Dungeon",
        "Dunbarton_Rabbie_High_2_Dungeon",
        "Dunbarton_Rabbie_High_3_Dungeon",
        "Dunbarton_Rabbie_High_Dungeon",
        "Dunbarton_Rabbie_Premium_Dungeon",
        "Dunbarton_Rabbie_Andras_Dungeon",
        "Dunbarton_Rabbie_Whiteday_Dungeon",
        "Dunbarton_Rabbie_G15_Creepy_Skull",
        "Dunbarton_Rabbie_G15_Creepy_Skull_Mid",
        "Dunbarton_Rabbie_G15_Creepy_Skull_Mid_renewal",
        "Dunbarton_Rabbie_G15_Creepy_Skull_High",
        "Dunbarton_Rabbie_Constellation_Dungeon",
        "Dunbarton_Rabbie_Samhain_SeananRP_Dungeon",
        "Dunbarton_Rabbie_Samhain_Dungeon",
        "Dunbarton_Rabbie_Samhain_Dungeon_Re",
        "Dunbarton_Rabbie_Dungeon_Renewal2016",
        "Dunbarton_Rabbie_Low_Dungeon_Renewal2016",
        "Dunbarton_Rabbie_Middle_Dungeon",
        "Dunbarton_Rabbie_High_Dungeon_Renewal2016",
        "Dunbarton_Rabbie_Low_Essential_Quset_Dungeon",
        "Dunbarton_Rabbie_High_Essential_Quset_Dungeon",
        "Dunbarton_Rabbie_Retro_Dungeon",
        "Dunbarton_Math_Music_Dungeon_Test_1",
        "Dunbarton_Math_Music_Dungeon_Test_2",
        "Dunbarton_Math_Music_Dungeon_Test_3",
        "Dunbarton_Math_Music_Dungeon_Test_4",
        "Dunbarton_Math_Music_Dungeon_Test_5",
        "Dunbarton_Math_Music_Dungeon_Test_6",
        "Dunbarton_Math_CriMath_Dungeon",
        "Dunbarton_Math_CriMath_Dungeon_H1",
        "Dunbarton_Math_CriMath_Dungeon_H2",
        "Dunbarton_Math_Valentine_Dungeon",
        "Dunbarton_Math_Dungeon_Recover",
        "Dunbarton_Math_Dungeon_Recover_Re2020",
        "Dunbarton_Math_Low_Dungeon_2012_SizeRenewal",
        "Dunbarton_Math_High_2_Dungeon_2012_SizeRenewal",
        "Dunbarton_Math_High_3_Dungeon_2012_SizeRenewal",
        "Dunbarton_Math_High_Dungeon_2012_SizeRenewal",
        "Dunbarton_Math_Japan_Event_Dungeon",
        "Dunbarton_Math_Husky_Event_Dungeon",
        "SAO_Dunbarton_Math_1",
        "SAO_Dunbarton_Math_2",
        "SAO_Dunbarton_Math_3",
        "SAO_Dunbarton_Math_4",
        "SAO_Dunbarton_Math_5",
        "Dunbarton_Math_Constellation_Dungeon",
        "Dunbarton_Math_Dungeon_Renewal2016",
        "Dunbarton_Math_Low_Dungeon_Renewal2016",
        "Dunbarton_Math_Middle_Dungeon",
        "Dunbarton_Math_High_Dungeon_Renewal2016",
        "Dunbarton_Math_G26_Dungeon",
        "Gairech_Fiodh_Dungeon_EU",
        "Gairech_Fiodh_Dungeon_Recover",
        "Gairech_Fiodh_Dungeon_Recover_Re2020",
        "Gairech_Fiodh_Middle_1_Dungeon",
        "Gairech_Fiodh_Middle_2_Dungeon",
        "Gairech_Fiodh_Middle_4_Dungeon",
        "Gairech_Fiodh_Cai_RP",
        "Gairech_Fiodh_High_Dungeon",
        "SAO_Gairech_Fiodh_1",
        "SAO_Gairech_Fiodh_2",
        "SAO_Gairech_Fiodh_3",
        "SAO_Gairech_Fiodh_4",
        "SAO_Gairech_Fiodh_5",
        "Gairech_Fiodh_Constellation_Dungeon",
        "Gairech_Fiodh_Dungeon_Renewal2016",
        "Gairech_Fiodh_Middle_Dungeon_Renewal2016",
        "Gairech_Fiodh_High_Dungeon_Renewal2016",
        "Bangor_Barri_Dungeon_Recover",
        "Bangor_Barri_Dungeon_Recover_easy",
        "Bangor_Barri_Dungeon_Paladin",
        "Bangor_Barri_High_2_Dungeon",
        "Bangor_Barripcbang_High_Dungeon",
        "Bangor_Barri_High_3_Dungeon",
        "Bangor_Barri_High_Dungeon",
        "Bangor_Barri_Japan_Event_Dungeon",
        "Bangor_Barri_Hidden_Gold_Dungeon",
        "Bangor_Barri_Dungeon_G9S1_easy",
        "Bangor_Barri_Dungeon_G9S1_normal",
        "Bangor_Barri_Dungeon_G9S1_hard",
        "Bangor_Barri_Constellation_Dungeon",
        "Bangor_Barri_Dungeon_Renewal2016",
        "Bangor_Barri_Low_Dungeon_Renewal2016",
        "Bangor_Barri_Middle_Dungeon",
        "Bangor_Barri_High_Dungeon_Renewal2016",
        "Bangor_Barri_Retro_Dungeon",
        "Bangor_Barri_G26_Dungeon",
        "Emain_Coill_Dungeon_Paladin",
        "Emain_Coill_Dungeon_Recover",
        "Emain_Coill_Dungeon_Recover_easy",
        "Emain_Coill_Dungeon_Gianticesprite",
        "Emain_Coill_Dungeon_G9_ElathaRP",
        "Emain_Coill_Dungeon_G9_ElathaRP_renewal",
        "Emain_Coill_Dungeon_G14S3_Golvan1",
        "Emain_Coill_Dungeon_G14S3_Golvan1_Mid",
        "Emain_Coill_Dungeon_G14S3_Golvan1_High",
        "Emain_Coill_Dungeon_G14S3_Golvan2",
        "Emain_Coill_Dungeon_G14S3_Golvan2_Mid",
        "Emain_Coill_Dungeon_G14S3_Golvan2_High",
        "Emain_Coill_Dungeon_G14S4_Ascon",
        "Emain_Coill_Dungeon_G14S4_Ascon_Mid",
        "Emain_Coill_Dungeon_G14S4_Ascon_High",
        "Emain_Coill_Dungeon_SummerEvent1st2011USA",
        "Emain_Coill_Constellation_Dungeon",
        "Emain_Coill_Dungeon_Renewal2016",
        "Emain_Coill_Low_Dungeon_Renewal2016",
        "Emain_Coill_Middle_Dungeon_Renewal2016",
        "Emain_Runda_Dungeon_G16S1_Shakespear",
        "Emain_Runda_Dungeon_G16S1_Shakespear_Mid",
        "Emain_Runda_Dungeon_G16S1_Shakespear_High",
        "Emain_Runda_Dungeon_G13_Easy",
        "Emain_Runda_Dungeon_G14S4_Ascon",
        "Emain_Runda_Dungeon_G14S4_Ascon_Mid",
        "Emain_Runda_Dungeon_G14S4_Ascon_High",
        "Emain_Runda_Dungeon_G13_Mid",
        "Emain_Runda_Dungeon_G13_Hard",
        "Emain_Runda_Dungeon_G2_Paladin_RP",
        "Emain_Runda_Dungeon_G12_HolyKnights",
        "Emain_Runda_Dungeon_G12_HolyKnights2",
        "Emain_Runda_Dungeon_G12_HolyKnights3",
        "Emain_Runda_Dungeon_G9_HolyKnights1",
        "Emain_Runda_Dungeon_G9_HolyKnights2",
        "Emain_Runda_Dungeon_G9_HolyKnights3",
        "Emain_Runda_Golden_Rat_Dungeon",
        "Emain_Runda_Dungeon_Recover",
        "Emain_Runda_Dungeon_Recover_easy",
        "Emain_Runda_Dungeon_Recover_easy_Re2020",
        "Emain_Runda_Hardmode_Dungeon",
        "Emain_Runda_Low_Hardmode_Dungeon",
        "Emain_Runda_High_Hardmode_Dungeon",
        "Emain_Runda_Constellation_Dungeon",
        "Emain_Runda_Dungeon_Renewal2016",
        "Emain_Runda_Low_Dungeon_Renewal2016",
        "Emain_Runda_High_Dungeon_Renewal2016",
        "Emain_Runda_Hardmode_Dungeon_Renewal2016",
        "Senmag_Peaca_Beginner_Dungeon",
        "Senmag_Peaca_Dungeon_Recover",
        "Senmag_Peaca_Dungeon_Recover_easy",
        "Senmag_Peaca_Low_Dungeon",
        "Senmag_Peaca_Dungeon_G11",
        "G12_Senmag_Peaca_Dungeon_Hard",
        "G12_Senmag_Peaca_Dungeon_Mid",
        "G12_Senmag_Peaca_Dungeon_Easy",
        "Senmag_Peaca_Middle_Dungeon",
        "SAO_Senmag_Peaca_1",
        "SAO_Senmag_Peaca_2",
        "SAO_Senmag_Peaca_3",
        "SAO_Senmag_Peaca_4",
        "SAO_Senmag_Peaca_5",
        "Senmag_Peaca_Constellation_Dungeon",
        "Senmag_Peaca_Dungeon_Renewal2016",
        "Senmag_Peaca_Low_Dungeon_Renewal2016",
        "Senmag_Peaca_Middle_Dungeon_Renewal2016",
        "Dugald_Keep_Dungeon",
        "Senmag_Keep_Dungeon",
        "Abbneagh_Keep_Dungeon",
        "Cuilin_Keep_Dungeon",
        "JG_Neko_Dungeon",
        "JG_Neko_Dungeon2",
        "JG_Neko_Dungeon3",
        "Tirnanog_Baol_Dungeon",
        "G1_37_C1_Tirnanog_Dungeon",
        "G3_DarkKnight_Tirnanog_Dungeon",
        "G3_DarkKnight_Tirnanog_Dungeon_g2jump_or_g3jump",
        "G3_DarkKnight_Tirnanog_Dungeon_g2jump_and_g3jump",
        "G3_DarkKnight_Tirnanog_Again_Dungeon",
        "G1RP_05_TirCho_Alby_Dungeon_gfMainStream2012Part1",
        "G1_10_Bangor_Barri_Dungeon_C1",
        "G1_10_Bangor_Barri_Dungeon_EU",
        "G1RP_15_Dunbarton_Rabbie_Dungeon_gfMainStream2012Part1",
        "G1RP_18_Dunbarton_Math_Dungeon_Re2020",
        "G1RP_25_Dunbarton_Rabbie_Dungeon_gfMainStream2012Part1",
        "G1RP_31_Dunbarton_Math_Dungeon_Re2020",
        "G1_39_Tirnanog_Dungeon_EU",
        "G1_39_Tirnanog_Dungeon_Again_EU",
        "G1_Gairech_Fiodh_Dungeon",
        "TirCho_Alby_Dungeon_Keith_RP",
        "G2_08_Dunbarton_Math_Dungeon_gfMainStream2012Part1",
        "G2_24_Bangor_Barri_Dungeon_gfMainStream2012Part1",
        "G2RP_28_TirCho_Ciar_Dungeon_human_gfMainStream2012Part1",
        "G2RP_28_TirCho_Ciar_Dungeon_elf_gfMainStream2012Part1",
        "G2RP_28_TirCho_Ciar_Dungeon_giant_gfMainStream2012Part1",
        "G2RP_Jump_TirCho_Ciar_Dungeon",
        "G2_04_Bangor_Barri_Dungeon_gfMainStream2012Part1",
        "G3_02_Bangor_Barri_Dungeon",
        "G3_11_Tirnanog_Baol_Dungeon",
        "G3_11_Tirnanog_Baol_Dungeon_easy",
        "G3_16_Tirnanog_Baol_Dungeon",
        "G3_16_Tirnanog_Baol_Dungeon_Test",
        "G3_16_Tirnanog_Baol_Dungeon_Re2020",
        "G3RP_DarkKnight_Bari_Dungeon",
        "Dungeon_Minigame_CatchingTail",
        "Festia_Minigame_CatchingTail",
        "test_dungeon",
        "karuforest_dungeon",
        "karuforest_dungeon_drama_ep2",
        "karuforest_dungeon_drama_ep2_bottom",
        "karuforest_dungeon_G10",
        "karuforest_dungeon_G10_renewal",
        "karuforest_twin_sword_dungeon",
        "KaruForest_Japan_Event_Dungeon",
        "karuforest_dungeon_G25",
        "potspider_leg_dungeon",
        "potspider_molar_dungeon",
        "potspider_claw_dungeon",
        "potspider_pot_dungeon",
        "potspider_poisongland_dungeon",
        "shining_potspider_dungeon",
        "Stonehound_ear_dungeon",
        "Stonehound_anklet_dungeon",
        "Stonehound_tail_dungeon",
        "Stonehound_tooth_dungeon",
        "Stonehound_claw_dungeon",
        "shining_stonehound_dungeon",
        "StoneBison_tail_dungeon",
        "StoneBison_tooth_dungeon",
        "StoneBison_hoof_dungeon",
        "StoneBison_horn_dungeon",
        "shining_stonebison_dungeon",
        "karuforest_WindBreaker_dungeon",
        "StoneZombie_circlet_dungeon",
        "StoneZombie_hairaccessory_dungeon",
        "StoneZombie_shoulderaccessory_dungeon",
        "StoneZombie_wristlet_dungeon",
        "StoneZombie_belt_dungeon",
        "StoneZombie_eye_dungeon",
        "shining_stonezombie_dungeon",
        "StoneImp_nose_dungeon",
        "StoneImp_ear_dungeon",
        "StoneImp_cap_dungeon",
        "StoneImp_capaccessory_dungeon",
        "StoneImp_sandal_dungeon",
        "StoneImp_jewel_dungeon",
        "shining_stoneimp_dungeon",
        "MaizPlain_dungeon",
        "MaizPlain_dungeon_g10",
        "MaizPlain_twin_sword_dungeon",
        "stonegargoyle_shoulderaccessory_dungeon",
        "stonegargoyle_glove_dungeon",
        "stonegargoyle_boots_dungeon",
        "shining_stonegargoyle_dungeon",
        "shining_stonegargoyle_dungeon_gfMainStream2012Part1",
        "MaizPlain_Japan_Event_dungeon",
        "maizplain_dungeon_Voight_RP",
        "maizplain_dungeon_Arneng_RP",
        "longa_desert_dungeon",
        "longa_desert_cubic_dungeon_G10",
        "longa_desert_dungeon_4thTaiwan",
        "longa_desert_topaz_dungeon",
        "longa_desert_emerald_dungeon",
        "longa_desert_amethyst_dungeon",
        "longa_desert_ruingadian_dungeon",
        "LongaDesert_Japan_Event_dungeon",
        "G7RP_ruway_longa_desert_dungeon",
        "longa_desert_dungeon_RP_Atrata",
        "longa_desert_dungeon_RP_Effie_Brother",
        "longa_desert_final_shot_dungeon",
        "longa_desert_andras_secret_dungeon",
        "longa_desert_dungeon_G10",
        "longa_desert_dungeon_SummerEvent1st2011USA",
        "longa_desert_dungeon_RP_Portia",
        "longa_desert_dungeon_RP_Portia_renewal",
        "par_dungeon",
        "par_dungeon_4thTaiwan",
        "par_dungeon_g10",
        "par_dungeon_g7s4",
        "par_dungeon_g8s1",
        "par_snow_crystal_dungeon",
        "par_dungeon_WindBreaker",
    };
}
