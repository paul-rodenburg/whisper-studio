namespace WhisperStudio.Speech;

// Pinned Hugging Face revisions. The first file in each group is the default.
internal static class ModelCatalog
{
    private const string Mirror = "sandrohanea/whisper.net/resolve/3172f1d6a8051229081aeb628e7021e0ee6217a3/";
    private const string ParakeetV2 = "JoaoZaokk/parakeet-tdt-0.6b-v2-ggml/resolve/873e1ee9a7e4871e407c77b2f413d8a5e8c0af17/";
    private const string ParakeetJa = "sakasegawa/parakeet-tdt_ctc-0.6b-ja-GGUF/resolve/a9bbd064d7bfb57804f5a919bb0446292e600e0d/";
    private const string Dialogue = "sakasegawa/parakeet-tdt_ctc-0.6b-ja-dialogue-GGUF/resolve/e61a8410766c464040e5c03bdafa75e39f885548/";
    private const string Cohere = "sakasegawa/cohere-transcribe-2.0-GGUF/resolve/2216e3e003943341daeebb0bdcd82cf9f749c188/";
    private const string Nano = "sakasegawa/cohere-transcribe-2.0-nano-GGUF/resolve/4155e4a616703c5ca9c62e75b3fb73c12abaaecf/";
    private const string Nemotron = "sakasegawa/Nemotron-3-Diarization-GGUF/resolve/9096d41cb78bba7ac882b96d453e25239eac692b/";
    private const string ParakeetV3 = "sakasegawa/parakeet-tdt-0.6b-v3-GGUF/resolve/b7ed82dbfba6e63da0ef9cf5104f5fc67da44414/";

    internal static Model[] Build()
    {
        var models = new List<Model>();
        void Add(string group, ModelFamily family, string? language, string source,
            params (string Precision, string Path, long Bytes, string Hash)[] files)
        {
            foreach (var file in files)
                models.Add(new Model(group, file.Precision, file.Path, file.Bytes, file.Hash, family, source, language));
        }

        Add("Whisper Base", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-base.bin", 147951465, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
            ("Q4_0", "q4_0/ggml-base.bin", 46471049, "b290745a596d1c667ee10ea33ac87757370327d58286769341ebcf052807798c"),
            ("Q4_1", "q4_1/ggml-base.bin", 50883241, "13af88702ae1449effc4f7a47cdf9def3fc22333b86948ddbcb425bbf5c326d7"),
            ("Q5_0", "q5_0/ggml-base.bin", 55295433, "0238cb211a43e8ec0c64c0c4f98d4dbd22682579fa2ab20b49f083c529e7d1f3"),
            ("Q5_1", "q5_1/ggml-base.bin", 59707625, "80147c665f9ac54ab8c3c7f55da90ac030ea40610495ba4dd0aa6304fd49d731"),
            ("Q8_0", "q8_0/ggml-base.bin", 81768585, "c577b9a86e7e048a0b7eada054f4dd79a56bbfa911fbdacf900ac5b567cbb7d9"));
        Add("Whisper Tiny", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-tiny.bin", 77691713, "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21"),
            ("Q4_0", "q4_0/ggml-tiny.bin", 25321817, "b19643e85a695ac4bd0576d43ae26641ca6d2f9cf3768ae57f20cfb7ade6fe56"),
            ("Q4_1", "q4_1/ggml-tiny.bin", 27598769, "ab31c56174eb98332972ed402ff486dd3b8c30143fc28719356aa7ee7de14470"),
            ("Q5_0", "q5_0/ggml-tiny.bin", 29875721, "bf65504605bf1b8c7775b641aae82990010ea27d589e3b84ac82592cbdd38ed0"),
            ("Q5_1", "q5_1/ggml-tiny.bin", 32152673, "798b1aa609b93763b7bcffec46b1ecad4fb87a0bcc2a4f0934554476b9207d9e"),
            ("Q8_0", "q8_0/ggml-tiny.bin", 43537433, "c2085835d3f50733e2ff6e4b41ae8a2b8d8110461e18821b09a15c40c42d1cca"));
        Add("Whisper Small", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-small.bin", 487601967, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
            ("Q4_0", "q4_0/ggml-small.bin", 145458015, "f6099c17a4305c6d173ef90ab6f15150dcbb85332b7831313bf36a378d7c5a85"),
            ("Q4_1", "q4_1/ggml-small.bin", 160333839, "08642d58aa9aaa2a348eb248f366096f6d109eddd00a4001c03fa4310e5f6850"),
            ("Q5_0", "q5_0/ggml-small.bin", 175209663, "23ad5215d37677f8eb8cbc41b4d0d4e451229f811be5206ff116dd9337eba748"),
            ("Q5_1", "q5_1/ggml-small.bin", 190085487, "52914f6730a59593fd6108d21dcac060a35ce569d9d70eec431e5623f387c82f"),
            ("Q8_0", "q8_0/ggml-small.bin", 264464607, "49c8fb02b65e6049d5fa6c04f81f53b867b5ec9540406812c643f177317f779f"));
        Add("Whisper Medium", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-medium.bin", 1533763059, "6c14d5adee5f86394037b4e4e8b59f1673b6cee10e3cf0b11bbdbee79c156208"),
            ("Q4_0", "q4_0/ggml-medium.bin", 444493363, "6c8fed17fcd5635c2bebe863e256556d51db335147f2e968349c69a9d0fb8e65"),
            ("Q4_1", "q4_1/ggml-medium.bin", 491852915, "79283fc1f9fe12ca3248543fbd54b73292164d8df5a16e095e2bceeaaabddf57"),
            ("Q5_0", "q5_0/ggml-medium.bin", 539212467, "22f1cfcb5cd29dcb9728c459ccf449ee9da4015008d784070627d41de364f0db"),
            ("Q5_1", "q5_1/ggml-medium.bin", 586572019, "01295f3a2f4fc82a4cd7bee0b2e64eac5d7eb959b6a71cbf7297095f1d001b01"),
            ("Q8_0", "q8_0/ggml-medium.bin", 823369779, "42a1ffcbe4167d224232443396968db4d02d4e8e87e213d3ee2e03095dea6502"));
        Add("Whisper Large v1", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-large-v1.bin", 3094623691, "7d99f41a10525d0206bddadd86760181fa920438b6b33237e3118ff6c83bb53d"),
            ("Q4_0", "q4_0/ggml-large-v1.bin", 888932891, "934a93ee6b62d45d9908631693997b7c20065f05e14df5f49cb0eb3e933b9a0b"),
            ("Q4_1", "q4_1/ggml-large-v1.bin", 984832491, "891b541626b4d5a6fe20035e3ec32c9d714fea1ac7e696dcdaebfe30a1126c64"),
            ("Q5_0", "q5_0/ggml-large-v1.bin", 1080732091, "c3536bee1f05c0e29a9a7d3fa6b45635ad1da068f2a8ee6fd154e0bf9196a8b6"),
            ("Q5_1", "q5_1/ggml-large-v1.bin", 1176631691, "81cf85e2d1808bf58607b173236b05abc5f081d58d6ad26cd520e354bbc96a96"),
            ("Q8_0", "q8_0/ggml-large-v1.bin", 1656129691, "d44614ad6b1d52dd5d0a907a9eaa6684d7bc3c52008f6281b0898aa754548f8a"));
        Add("Whisper Large v2", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-large-v2.bin", 3094623691, "9a423fe4d40c82774b6af34115b8b935f34152246eb19e80e376071d3f999487"),
            ("Q4_0", "q4_0/ggml-large-v2.bin", 888932891, "875c75c0a0b455cb90e48ff10019496b1b39d6c4c4dc09ec63cb6d2285508a77"),
            ("Q4_1", "q4_1/ggml-large-v2.bin", 984832491, "e448d292cf4be9d897db0823283ae88127d625bb53f70c3faf50eacb07eb33c7"),
            ("Q5_0", "q5_0/ggml-large-v2.bin", 1080732091, "63115269850adc20ee3f7fa3567d318983c81c7d6afe139b1abb7513823d0958"),
            ("Q5_1", "q5_1/ggml-large-v2.bin", 1176631691, "82ef6e201f27a9b2ec550d86a33d80d9c82de0d036225d3b6e5fc2fa45d86a8b"),
            ("Q8_0", "q8_0/ggml-large-v2.bin", 1656129691, "fef54e6d898246a65c8285bfa83bd1807e27fadf54d5d4e81754c47634737e8c"));
        Add("Whisper Large v3", ModelFamily.Whisper, null, Mirror,
            ("F16", "classic/ggml-large-v3.bin", 3095033483, "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2"),
            ("Q4_0", "q4_0/ggml-large-v3.bin", 889340843, "e002bafb9831c78dcee921e152611fb7e4d9c70d60f9eb46401783d3f861e7c3"),
            ("Q4_1", "q4_1/ggml-large-v3.bin", 985240523, "1481ca8832e4a1755f03d9d8ee1ddb78615efa5e36621ae0ae5d4a25ebdd9b11"),
            ("Q5_0", "q5_0/ggml-large-v3.bin", 1081140203, "d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1"),
            ("Q5_1", "q5_1/ggml-large-v3.bin", 1177039883, "fd2f2d00df064ba52640a97ac17433a8b17285a335ac45e3dba254f2bacf6720"),
            ("Q8_0", "q8_0/ggml-large-v3.bin", 1656538283, "24bc434f372355688ab9a623077a63e5361a1c41f4d8d648977e39f9b060f09e"));
        Add("Whisper Large v3 Turbo", ModelFamily.Whisper, null, Mirror,
            ("Q5_0", "q5_0/ggml-large-v3-turbo.bin", 574041195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
            ("Q4_0", "q4_0/ggml-large-v3-turbo.bin", 473992235, "2ceb779ca61ce46ed6e9aa43c4a0f8a89a37f683df3c0ba3119238fcd5852155"),
            ("Q4_1", "q4_1/ggml-large-v3-turbo.bin", 524016715, "ad450460827207479eabd4e2561f28b90df61aed8fe0e3e40a296cf0d297fa55"),
            ("Q5_1", "q5_1/ggml-large-v3-turbo.bin", 624065675, "05265418cae607e28c62db4095612e2c1967885d87cbda5a104834414b563ac8"),
            ("Q8_0", "q8_0/ggml-large-v3-turbo.bin", 874188075, "317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1"),
            ("F16", "classic/ggml-large-v3-turbo.bin", 1624555275, "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69"));
        Add("Whisper Tiny.en", ModelFamily.Whisper, "en", Mirror,
            ("F16", "classic/ggml-tiny.en.bin", 77704715, "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f"),
            ("Q4_0", "q4_0/ggml-tiny.en.bin", 25335371, "3653b98189ab4dab967110b355a863722213dfac63ca76691b149f79d7b33831"),
            ("Q4_1", "q4_1/ggml-tiny.en.bin", 27612299, "665ebab7c59736f332d169d07b8debfd735f3c80069cb45e9001ca5f211f3ebe"),
            ("Q5_0", "q5_0/ggml-tiny.en.bin", 29889227, "3d11806c1fec19226f210c5286f58ef8c0e883c8b1f6a8a9c695c3b1fee35ce8"),
            ("Q5_1", "q5_1/ggml-tiny.en.bin", 32166155, "20997113f1fa483058c65fa5959a1027887a823db39ac5de6c78c272e2dd5aac"),
            ("Q8_0", "q8_0/ggml-tiny.en.bin", 43550795, "5bc2b3860aa151a4c6e7bb095e1fcce7cf12c7b020ca08dcec0c6d018bb7dd94"));
        Add("Whisper Base.en", ModelFamily.Whisper, "en", Mirror,
            ("F16", "classic/ggml-base.en.bin", 147964211, "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002"),
            ("Q4_0", "q4_0/ggml-base.en.bin", 46484531, "061f5bbb87a81ce67bc45642b3f92233bfa380e4b58c909dc3e6c6e3dc0d3c7d"),
            ("Q4_1", "q4_1/ggml-base.en.bin", 50896691, "26988746979a253e2aa7ccd2356772c3d2764b818f4cdd6ada4bb703b745e79d"),
            ("Q5_0", "q5_0/ggml-base.en.bin", 55308851, "ab8c5e525f2f38ca53ab6d7410cd805880e3598a9e9e6814bf81ad5469ec95fe"),
            ("Q5_1", "q5_1/ggml-base.en.bin", 59721011, "d5a31f612632c307d1e09d1d64c49282e9adf71fe4e5853d73896d820764de89"),
            ("Q8_0", "q8_0/ggml-base.en.bin", 81781811, "a4d4a0768075e13cfd7e19df3ae2dbc4a68d37d36a7dad45e8410c9a34f8c87e"));
        Add("Whisper Small.en", ModelFamily.Whisper, "en", Mirror,
            ("F16", "classic/ggml-small.en.bin", 487614201, "c6138d6d58ecc8322097e0f987c32f1be8bb0a18532a3f88f734d1bbf9c41e5d"),
            ("Q4_0", "q4_0/ggml-small.en.bin", 145471353, "37eb5db9875dae4fdf9b2727459ccbf2ee8ba9ef5590655bb13a7b573aae241b"),
            ("Q4_1", "q4_1/ggml-small.en.bin", 160347129, "572a5a7ad5ca3b279f2d3b325186880768341fa477757013720ecffa5da6d05b"),
            ("Q5_0", "q5_0/ggml-small.en.bin", 175222905, "785eb47dbbcdbaaeb7ccf4921477ca3b7efc509792ec50ee68e73b5a8af8dc70"),
            ("Q5_1", "q5_1/ggml-small.en.bin", 190098681, "dff705e279bda34c3064c6e69657c71d476787a51c318f26028dad223445f062"),
            ("Q8_0", "q8_0/ggml-small.en.bin", 264477561, "67a179f608ea6114bd3fdb9060e762b588a3fb3bd00c4387971be4d177958067"));
        Add("Whisper Medium.en", ModelFamily.Whisper, "en", Mirror,
            ("F16", "classic/ggml-medium.en.bin", 1533774781, "cc37e93478338ec7700281a7ac30a10128929eb8f427dda2e865faa8f6da4356"),
            ("Q4_0", "q4_0/ggml-medium.en.bin", 444506557, "a552c6beb1bb9cfa6747a4ca128c5693bc582520d383750511dc7e99b1328fbe"),
            ("Q4_1", "q4_1/ggml-medium.en.bin", 491866045, "e9c618bbde0722f27993c258852f3795041aa711029c5cdfcd7bebcbbb472126"),
            ("Q5_0", "q5_0/ggml-medium.en.bin", 539225533, "281d4ed3dbc0be071eaf3ee3d9c1b1fac6eb8517387244f3b6fe6ddf733dd32c"),
            ("Q5_1", "q5_1/ggml-medium.en.bin", 586585021, "ba60b7448cca675f4a9ae95bedce299090698d978d28de3f29ed9ae672cb873e"),
            ("Q8_0", "q8_0/ggml-medium.en.bin", 823382461, "43fa2cd084de5a04399a896a9a7a786064e221365c01700cea4666005218f11c"));
        Add("NVIDIA Parakeet v3", ModelFamily.Parakeet, null, Mirror,
            ("Q8_0", "parakeet/ggml-parakeet-tdt-0.6b-v3-q8_0.bin", 668757119, "4d64e9e96c2792186d072fde0034df0ad670cf680a2f53069052ead827fd600e"),
            ("Q4_0", "parakeet/ggml-parakeet-tdt-0.6b-v3-q4_0.bin", 355615679, "aa7fe2f5fb47d863ca23e8b1d490632d63a2599f515268b6d6bd656158dad45e"),
            ("Q4_K", "parakeet/ggml-parakeet-tdt-0.6b-v3-q4_k.bin", 415611879, "8b205b8b39c6535e153de6fb11c51db46125d45c4f16ba496fe41a0fe71b885e"),
            ("F16", "parakeet/ggml-parakeet-tdt-0.6b-v3-f16.bin", 1255897319, "833bffc9513b2cae867ee9e51633cfd11e4d51aaa5597c8ac02159385a2b426f"),
            ("F32", "parakeet/ggml-parakeet-tdt-0.6b-v3-f32.bin", 2508463079, "b17956ca991a7f084c978a8a9d4c9785864260b6dd9b72f884344759d913ae7f"));
        Add("NVIDIA Parakeet v3", ModelFamily.Parakeet, null, ParakeetV3,
            ("Q5_K", "parakeet-tdt-0.6B-v3-Q5_K.gguf", 439747488, "607e89af2cf06099df5aac9ae4f6a1abe09a29656e75710079bbe84156568a4b"),
            ("Q6_K", "parakeet-tdt-0.6B-v3-Q6_K.gguf", 520625056, "e67bf221e89d042daa7da39457c97895fae9296e8bb441b83d50e800900267bb"));
        Add("NVIDIA Parakeet v2", ModelFamily.Parakeet, "en", ParakeetV2,
            ("Q8_0", "ggml-parakeet-tdt-0.6b-v2-q8_0.bin", 658909748, "668e1daca59c7a7b0c5072624e5c4abf99b84b60cee29cf2d0c82f1c9b97baa2"),
            ("Q4_0", "ggml-parakeet-tdt-0.6b-v2-q4_0.bin", 350355828, "177dc926c2b6c14a34c167f740042275a300f0f0f910aa3934bb368ea2089e2b"),
            ("Q5_0", "ggml-parakeet-tdt-0.6b-v2-q5_0.bin", 427494308, "f2d2b6eabaf77c8c67109e365db72fc4e20d69b52d1af184f3211ec7c530ae04"),
            ("F16", "ggml-parakeet-tdt-0.6b-v2-f16.bin", 1237448348, "1af0aed998520343d0f9b9b96b3b351accccb2d87a53c98f08015c5b408256cd"));
        Add("NVIDIA Parakeet JA", ModelFamily.Parakeet, "ja", ParakeetJa,
            ("Q8_0", "parakeet-tdt_ctc-0.6B-ja-Q8_0.gguf", 661012416, "6ff90c5240f0778dfb44816916eb3c8e634645e120170d6ae43c0f50a11d79d0"),
            ("Q4_K", "parakeet-tdt_ctc-0.6B-ja-Q4_K.gguf", 357318592, "3eb2e75ccef3169d54f8a256ff593c73b3302b33ae4a3accbae10fee0dc8c800"),
            ("Q5_K", "parakeet-tdt_ctc-0.6B-ja-Q5_K.gguf", 433242048, "3c2d57243a4ccd0013596edf8d3201aeff6446d22229330adca70f6ba2c6071a"),
            ("Q6_K", "parakeet-tdt_ctc-0.6B-ja-Q6_K.gguf", 513910720, "98cf616f93bc46076174b02050d108a2774e45497aa79cdf2d57b0706af8edbf"),
            ("F16", "parakeet-tdt_ctc-0.6B-ja-F16.gguf", 1240656832, "71ddc10381a9d3b59e18fbc51422059293f1268676b1ca62adb45b791df05497"));
        Add("Parakeet JA Dialogue", ModelFamily.Parakeet, "ja", Dialogue,
            ("Q8_0", "parakeet-tdt_ctc-0.6B-ja-dialogue-Q8_0.gguf", 661012608, "d0239343a9148010e54e55e24b703395a356a06d50980494b3f2d15ac26d3ab3"),
            ("Q4_K", "parakeet-tdt_ctc-0.6B-ja-dialogue-Q4_K.gguf", 357318784, "e198ab988cecbfaabba1cde1ae4b0dec0e8adc4ab729c4e54fcad2c1937775a7"),
            ("Q5_K", "parakeet-tdt_ctc-0.6B-ja-dialogue-Q5_K.gguf", 433242240, "1a0f49d2748e4856f49f16964a2789cc70843d3155d45f2cabc495103fb1aeda"),
            ("Q6_K", "parakeet-tdt_ctc-0.6B-ja-dialogue-Q6_K.gguf", 513910912, "7f3dfad8160b948c05c85bb30cb0932851a15f96d90824f4b59ed8e3b7224d99"),
            ("F16", "parakeet-tdt_ctc-0.6B-ja-dialogue-F16.gguf", 1240657056, "ae22c518bba62ed6ad6e87df2f28c12cb85a8d1022d891c10700c46706841d9a"));
        Add("Cohere Transcribe 2", ModelFamily.Cohere, null, Cohere,
            ("Q8_0", "cohere-transcribe-2.1B-v2.0-Q8_0.gguf", 2294619296, "1c4cd29d85424305b0f9b0b16b730a153e36fd0dd80f1e66a0f2f120c31caf7a"),
            ("Q4_K", "cohere-transcribe-2.1B-v2.0-Q4_K.gguf", 1223161888, "f211ccfaa8babe6765906848b49d4e348d40f7132cae4634ba68664f440615c2"),
            ("Q5_K", "cohere-transcribe-2.1B-v2.0-Q5_K.gguf", 1491026240, "67b4d3e5f1bb0d3fe90db3627050397a8edf67bb7c00e507951c451a81cd6c2b"),
            ("Q6_K", "cohere-transcribe-2.1B-v2.0-Q6_K.gguf", 1775632128, "fc4a08f48ed1f4c7c27a85b79ea7c20fd20036cd4f3bae0b7e183c7ba5c80bbe"),
            ("F16", "cohere-transcribe-2.1B-v2.0-F16.gguf", 4303601856, "30b03b3425be979750912f9feca47a813e44e30a4838324d5ba022dbb42a8262"));
        Add("Cohere Transcribe 2 Nano", ModelFamily.Cohere, null, Nano,
            ("Q8_0", "cohere-transcribe-456M-v2.0-Q8_0.gguf", 493259520, "5c697c255404e2dfc006c96500d34db677f2c750172065f5ff1ff3ce982fc672"),
            ("Q4_K", "cohere-transcribe-456M-v2.0-Q4_K.gguf", 266591104, "12e2d898e7df4261f96333448478e64f96d28c9d6543a2561021d9fd79349078"),
            ("Q5_K", "cohere-transcribe-456M-v2.0-Q5_K.gguf", 323258208, "3d302912d2d61db4de9af715f36223272f968001694c5151c7d618ad4929614f"),
            ("Q6_K", "cohere-transcribe-456M-v2.0-Q6_K.gguf", 383467008, "c1e78a7e01e811501870e8290df9eea3ab6c7de59826e6e3bb7399cab995bd63"),
            ("F16", "cohere-transcribe-456M-v2.0-F16.gguf", 918262752, "8649fb005a0d5dec74215d17cf013dfc98fbd355bbe7452e6de2d5548fc22b9d"));
        Add("NVIDIA Nemotron 3 Diarization", ModelFamily.Diarization, null, Nemotron,
            ("Q8_0", "Nemotron-3-Diarization-99M-Q8_0.gguf", 106179488, "336df6350dce2ea5ff06aa6e2b249d331a859ced13305fbb45c44bdb3c0abe20"),
            ("F16", "Nemotron-3-Diarization-99M-F16.gguf", 199015264, "ce6dc36d68d97c9ef80c93195b8712bb24f66045318e5ed452ef95cf152d8020"),
            ("F32", "Nemotron-3-Diarization-99M-F32.gguf", 397065056, "189427ebbe4668c71be376e97ba699fce90b13f312ff169c7a60e6a50fd9154e"));
        return models.ToArray();
    }
}
