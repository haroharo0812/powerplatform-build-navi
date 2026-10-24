/* =====================================================================
   Power Platform 構築手順ナビ  スキーマ定義
   対象: SQL Server 2022 Express (.\SQLEXPRESS)
   実行: sqlcmd -S .\SQLEXPRESS -E -f 65001 -b -i db\01_schema.sql
   ※ BOM 無し UTF-8 のため -f 65001 を必ず付ける
   ※ 何度流しても安全（無い物だけ作る）
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF DB_ID('PpBuildNaviDb') IS NULL
BEGIN
    CREATE DATABASE PpBuildNaviDb;
END
GO

/* SQL Server Express は新しい DB を AUTO_CLOSE ON で作る。使っていない間に DB が閉じ、
   アプリを起動するたびに開き直して数秒遅れるので OFF にする（既にある DB にも効く） */
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'PpBuildNaviDb' AND is_auto_close_on = 1)
    ALTER DATABASE [PpBuildNaviDb] SET AUTO_CLOSE OFF;
GO

ALTER DATABASE PpBuildNaviDb SET RECOVERY SIMPLE;
GO

USE PpBuildNaviDb;
GO

/* =====================================================================
   マスタ（seed フォルダーのテキストから起動時に同期する。手で編集しない）
   ===================================================================== */

/* 機能群（Power Apps キャンバス / Power Automate クラウドフロー / Dynamics 365 Sales など） */
IF OBJECT_ID('dbo.m_feature') IS NULL
BEGIN
    CREATE TABLE dbo.m_feature
    (
        feature_code     varchar(40)    NOT NULL,
        brand            nvarchar(60)   NOT NULL,
        name             nvarchar(120)  NOT NULL,
        summary          nvarchar(1000) NOT NULL,
        license_note     nvarchar(1000) NULL,
        release_products nvarchar(400)  NULL,  /* リリース計画の製品名（| 区切り） */
        catalog_product  varchar(80)    NULL,  /* Learn カタログの製品 ID */
        whats_new_doc    nvarchar(300)  NULL,
        requires         varchar(200)   NULL,  /* 前提となる機能群（, 区切り） */
        selectable       bit            NOT NULL CONSTRAINT DF_m_feature_sel DEFAULT 1,
        is_premium       bit            NOT NULL CONSTRAINT DF_m_feature_prem DEFAULT 0,
        sort_no          int            NOT NULL,
        CONSTRAINT PK_m_feature PRIMARY KEY (feature_code)
    );
END
GO

/* 最新仕様の取得元（Microsoft Learn の目次 JSON） */
IF OBJECT_ID('dbo.m_spec_source') IS NULL
BEGIN
    CREATE TABLE dbo.m_spec_source
    (
        source_code  varchar(40)   NOT NULL,
        feature_code varchar(40)   NULL,
        name         nvarchar(120) NOT NULL,
        toc_path     nvarchar(300) NOT NULL,  /* 例: power-automate  → https://learn.microsoft.com/ja-jp/power-automate/toc.json */
        sort_no      int           NOT NULL,
        CONSTRAINT PK_m_spec_source PRIMARY KEY (source_code)
    );
END
GO

/* 希望（質問）と選択肢 */
IF OBJECT_ID('dbo.m_question') IS NULL
BEGIN
    CREATE TABLE dbo.m_question
    (
        question_code varchar(40)    NOT NULL,
        text          nvarchar(200)  NOT NULL,
        help          nvarchar(1000) NULL,
        sort_no       int            NOT NULL,
        CONSTRAINT PK_m_question PRIMARY KEY (question_code)
    );
END
GO

IF OBJECT_ID('dbo.m_choice') IS NULL
BEGIN
    CREATE TABLE dbo.m_choice
    (
        question_code varchar(40)   NOT NULL,
        choice_code   varchar(40)   NOT NULL,
        text          nvarchar(200) NOT NULL,
        is_default    bit           NOT NULL CONSTRAINT DF_m_choice_def DEFAULT 0,
        adds_feature  varchar(200)  NULL,  /* この選択肢を選ぶと自動で加わる機能群（, 区切り） */
        is_premium    bit           NOT NULL CONSTRAINT DF_m_choice_prem DEFAULT 0,
        sort_no       int           NOT NULL,
        CONSTRAINT PK_m_choice PRIMARY KEY (question_code, choice_code),
        CONSTRAINT FK_m_choice_question FOREIGN KEY (question_code) REFERENCES dbo.m_question (question_code)
    );
END
GO

/* 選択の組み合わせで手順書の冒頭に出す注意 */
IF OBJECT_ID('dbo.m_rule') IS NULL
BEGIN
    CREATE TABLE dbo.m_rule
    (
        rule_key  varchar(60)    NOT NULL,
        level     nvarchar(20)   NOT NULL,
        when_expr nvarchar(400)  NOT NULL,
        message   nvarchar(1000) NOT NULL,
        sort_no   int            NOT NULL,
        CONSTRAINT PK_m_rule PRIMARY KEY (rule_key)
    );
END
GO

/* 機能群ごとの手順テンプレート */
IF OBJECT_ID('dbo.m_step') IS NULL
BEGIN
    CREATE TABLE dbo.m_step
    (
        step_key     varchar(80)    NOT NULL,   /* 例: CANVAS_APP.create */
        feature_code varchar(40)    NOT NULL,
        phase        tinyint        NOT NULL,   /* 1 事前準備 / 2 構築 / 3 設定・連携 / 4 テスト・展開 / 5 運用 */
        sort_no      int            NOT NULL,
        title        nvarchar(200)  NOT NULL,
        when_expr    nvarchar(400)  NULL,       /* 例: storage=sharepoint;license!=m365 */
        doc_ref      nvarchar(400)  NULL,       /* Learn のページキー（例: power-automate/add-condition）または https URL */
        minutes      int            NOT NULL CONSTRAINT DF_m_step_min DEFAULT 0,
        body         nvarchar(max)  NOT NULL,
        check_text   nvarchar(2000) NULL,
        CONSTRAINT PK_m_step PRIMARY KEY (step_key),
        CONSTRAINT FK_m_step_feature FOREIGN KEY (feature_code) REFERENCES dbo.m_feature (feature_code)
    );
    CREATE INDEX IX_m_step_feature ON dbo.m_step (feature_code, phase, sort_no);
END
GO

/* 業務シナリオ（業務効率化例など） */
IF OBJECT_ID('dbo.m_scenario') IS NULL
BEGIN
    CREATE TABLE dbo.m_scenario
    (
        scenario_code varchar(40)    NOT NULL,
        category      nvarchar(60)   NOT NULL,
        name          nvarchar(120)  NOT NULL,
        summary       nvarchar(1000) NOT NULL,
        effect        nvarchar(1000) NULL,
        features      varchar(400)   NOT NULL,  /* 使う機能群（, 区切り） */
        presets       varchar(400)   NULL,      /* 希望の初期値（例: storage=sharepoint;notify=teams） */
        sort_no       int            NOT NULL,
        CONSTRAINT PK_m_scenario PRIMARY KEY (scenario_code)
    );
END
GO

/* シナリオ固有の手順（リストの列設計・承認経路など） */
IF OBJECT_ID('dbo.m_scenario_step') IS NULL
BEGIN
    CREATE TABLE dbo.m_scenario_step
    (
        step_key      varchar(80)    NOT NULL,
        scenario_code varchar(40)    NOT NULL,
        feature_code  varchar(40)    NOT NULL,  /* どの機能群の章に差し込むか */
        phase         tinyint        NOT NULL,
        sort_no       int            NOT NULL,
        title         nvarchar(200)  NOT NULL,
        when_expr     nvarchar(400)  NULL,
        doc_ref       nvarchar(400)  NULL,
        minutes       int            NOT NULL CONSTRAINT DF_m_sstep_min DEFAULT 0,
        body          nvarchar(max)  NOT NULL,
        check_text    nvarchar(2000) NULL,
        CONSTRAINT PK_m_scenario_step PRIMARY KEY (step_key),
        CONSTRAINT FK_m_sstep_scenario FOREIGN KEY (scenario_code) REFERENCES dbo.m_scenario (scenario_code)
    );
END
GO

/* seed ファイルの取り込み記録（内容が変わったときだけ同期し直す） */
IF OBJECT_ID('dbo.m_seed_info') IS NULL
BEGIN
    CREATE TABLE dbo.m_seed_info
    (
        seed_key   varchar(40)    NOT NULL,
        seed_hash  varchar(80)    NOT NULL,
        summary    nvarchar(400)  NULL,
        loaded_at  datetime2(0)   NOT NULL CONSTRAINT DF_m_seed_loaded DEFAULT SYSDATETIME(),
        CONSTRAINT PK_m_seed_info PRIMARY KEY (seed_key)
    );
END
GO

/* =====================================================================
   最新仕様（ボタン操作でダウンロードして構築する）
   ===================================================================== */

IF OBJECT_ID('dbo.t_spec_run') IS NULL
BEGIN
    CREATE TABLE dbo.t_spec_run
    (
        run_id           int IDENTITY(1,1) NOT NULL,
        started_at       datetime2(0)  NOT NULL CONSTRAINT DF_t_spec_run_start DEFAULT SYSDATETIME(),
        finished_at      datetime2(0)  NULL,
        status           varchar(20)   NOT NULL,  /* running / success / partial / failed / cancelled */
        options          nvarchar(400) NULL,
        toc_pages        int           NOT NULL CONSTRAINT DF_t_spec_run_toc DEFAULT 0,
        new_pages        int           NOT NULL CONSTRAINT DF_t_spec_run_new DEFAULT 0,
        removed_pages    int           NOT NULL CONSTRAINT DF_t_spec_run_rem DEFAULT 0,
        detail_pages     int           NOT NULL CONSTRAINT DF_t_spec_run_det DEFAULT 0,
        changed_pages    int           NOT NULL CONSTRAINT DF_t_spec_run_chg DEFAULT 0,
        release_features int           NOT NULL CONSTRAINT DF_t_spec_run_rel DEFAULT 0,
        new_features     int           NOT NULL CONSTRAINT DF_t_spec_run_newrel DEFAULT 0,
        modules          int           NOT NULL CONSTRAINT DF_t_spec_run_mod DEFAULT 0,
        error_count      int           NOT NULL CONSTRAINT DF_t_spec_run_err DEFAULT 0,
        message          nvarchar(max) NULL,
        CONSTRAINT PK_t_spec_run PRIMARY KEY (run_id)
    );
END
GO

IF OBJECT_ID('dbo.t_spec_run_log') IS NULL
BEGIN
    CREATE TABLE dbo.t_spec_run_log
    (
        log_id    bigint IDENTITY(1,1) NOT NULL,
        run_id    int            NOT NULL,
        logged_at datetime2(0)   NOT NULL CONSTRAINT DF_t_spec_log_at DEFAULT SYSDATETIME(),
        level     varchar(10)    NOT NULL,
        message   nvarchar(2000) NOT NULL,
        CONSTRAINT PK_t_spec_run_log PRIMARY KEY (log_id),
        CONSTRAINT FK_t_spec_log_run FOREIGN KEY (run_id) REFERENCES dbo.t_spec_run (run_id) ON DELETE CASCADE
    );
    CREATE INDEX IX_t_spec_run_log_run ON dbo.t_spec_run_log (run_id, log_id);
END
GO

/* 公式ドキュメントのページ（目次から取得。本文の要点は手順で参照するページだけ取得） */
IF OBJECT_ID('dbo.t_doc_page') IS NULL
BEGIN
    CREATE TABLE dbo.t_doc_page
    (
        page_key          nvarchar(400)  NOT NULL,  /* 例: power-automate/add-condition（小文字・末尾スラッシュ無し） */
        source_code       varchar(40)    NOT NULL,
        toc_title         nvarchar(400)  NOT NULL,
        breadcrumb        nvarchar(1200) NOT NULL,
        url               nvarchar(800)  NOT NULL,
        is_current        bit            NOT NULL CONSTRAINT DF_t_doc_page_cur DEFAULT 1,
        first_seen_run    int            NOT NULL,
        last_seen_run     int            NOT NULL,
        page_title        nvarchar(400)  NULL,
        description       nvarchar(1200) NULL,
        ms_date           date           NULL,
        prev_ms_date      date           NULL,
        updated_at        datetime2(0)   NULL,
        git_url           nvarchar(800)  NULL,
        detail_fetched_at datetime2(0)   NULL,
        detail_status     nvarchar(200)  NULL,
        CONSTRAINT PK_t_doc_page PRIMARY KEY (page_key)
    );
    CREATE INDEX IX_t_doc_page_source ON dbo.t_doc_page (source_code, is_current);
END
GO

IF OBJECT_ID('dbo.t_doc_heading') IS NULL
BEGIN
    CREATE TABLE dbo.t_doc_heading
    (
        page_key nvarchar(400) NOT NULL,
        seq      int           NOT NULL,
        level    tinyint       NOT NULL,
        text     nvarchar(400) NOT NULL,
        CONSTRAINT PK_t_doc_heading PRIMARY KEY (page_key, seq),
        CONSTRAINT FK_t_doc_heading_page FOREIGN KEY (page_key) REFERENCES dbo.t_doc_page (page_key) ON DELETE CASCADE
    );
END
GO

/* 公式ページ内の番号付き手順（ol > li の先頭段落） */
IF OBJECT_ID('dbo.t_doc_step') IS NULL
BEGIN
    CREATE TABLE dbo.t_doc_step
    (
        page_key nvarchar(400)  NOT NULL,
        seq      int            NOT NULL,
        heading  nvarchar(400)  NULL,
        text     nvarchar(1000) NOT NULL,
        CONSTRAINT PK_t_doc_step PRIMARY KEY (page_key, seq),
        CONSTRAINT FK_t_doc_step_page FOREIGN KEY (page_key) REFERENCES dbo.t_doc_page (page_key) ON DELETE CASCADE
    );
END
GO

/* リリース計画（Dynamics 365 / Power Platform リリース プランナー） */
IF OBJECT_ID('dbo.t_release_feature') IS NULL
BEGIN
    CREATE TABLE dbo.t_release_feature
    (
        release_plan_id     varchar(40)    NOT NULL,
        product_name        nvarchar(200)  NOT NULL,
        feature_name        nvarchar(600)  NOT NULL,
        investment_area     nvarchar(300)  NULL,
        enabled_for         nvarchar(300)  NULL,
        preview_date        date           NULL,
        ga_date             date           NULL,
        preview_wave        nvarchar(60)   NULL,
        ga_wave             nvarchar(60)   NULL,
        business_value      nvarchar(max)  NULL,
        feature_details     nvarchar(max)  NULL,
        japan_availability  nvarchar(100)  NULL,
        japanese_available  nvarchar(100)  NULL,
        last_git_commit     date           NULL,
        is_current          bit            NOT NULL CONSTRAINT DF_t_rel_cur DEFAULT 1,
        first_seen_run      int            NOT NULL,
        last_seen_run       int            NOT NULL,
        CONSTRAINT PK_t_release_feature PRIMARY KEY (release_plan_id)
    );
    CREATE INDEX IX_t_release_feature_product ON dbo.t_release_feature (product_name, is_current);
END
GO

/* Microsoft Learn のトレーニング モジュール（学習リソースとして付録に載せる） */
IF OBJECT_ID('dbo.t_learn_module') IS NULL
BEGIN
    CREATE TABLE dbo.t_learn_module
    (
        uid              nvarchar(300)  NOT NULL,
        product          varchar(80)    NOT NULL,
        title            nvarchar(400)  NOT NULL,
        summary          nvarchar(2000) NULL,
        url              nvarchar(800)  NOT NULL,
        duration_minutes int            NOT NULL,
        levels           nvarchar(200)  NULL,
        roles            nvarchar(400)  NULL,
        popularity       float          NOT NULL,
        last_modified    datetime2(0)   NULL,
        last_seen_run    int            NOT NULL,
        CONSTRAINT PK_t_learn_module PRIMARY KEY (uid, product)
    );
END
GO

/* =====================================================================
   生成した構築手順書
   ===================================================================== */
IF OBJECT_ID('dbo.t_guide') IS NULL
BEGIN
    CREATE TABLE dbo.t_guide
    (
        guide_id      int IDENTITY(1,1) NOT NULL,
        title         nvarchar(300)  NOT NULL,
        mode          varchar(20)    NOT NULL,   /* feature / scenario */
        scenario_code varchar(40)    NULL,
        features      varchar(600)   NOT NULL,
        choices       varchar(600)   NOT NULL,
        spec_run_id   int            NULL,
        spec_as_of    datetime2(0)   NULL,
        chapter_count int            NOT NULL,
        step_count    int            NOT NULL,
        warning_count int            NOT NULL,
        total_minutes int            NOT NULL,
        guide_json    nvarchar(max)  NOT NULL,
        created_at    datetime2(0)   NOT NULL CONSTRAINT DF_t_guide_created DEFAULT SYSDATETIME(),
        CONSTRAINT PK_t_guide PRIMARY KEY (guide_id)
    );
END
GO

/* =====================================================================
   シナリオ候補（公開情報から探して、任意で追加する）
   ===================================================================== */

/* 機能群を推定するためのキーワード（既存 DB には列を足す） */
IF COL_LENGTH('dbo.m_feature', 'keywords') IS NULL
BEGIN
    ALTER TABLE dbo.m_feature ADD keywords nvarchar(600) NULL;
END
GO

/* 公開シナリオ集の取得元（Learn の目次のうち、指定した場所の配下を候補にする） */
IF OBJECT_ID('dbo.m_case_source') IS NULL
BEGIN
    CREATE TABLE dbo.m_case_source
    (
        source_code varchar(40)   NOT NULL,
        name        nvarchar(200) NOT NULL,
        toc_path    nvarchar(300) NOT NULL,
        include     nvarchar(300) NOT NULL,  /* 目次パスからの相対（, 区切り）例: reference-architectures/ */
        sort_no     int           NOT NULL,
        CONSTRAINT PK_m_case_source PRIMARY KEY (source_code)
    );
END
GO

/* 見つけたシナリオ候補。出典 URL ごとに 1 行。追加・除外の状態を持つ */
IF OBJECT_ID('dbo.t_scenario_candidate') IS NULL
BEGIN
    CREATE TABLE dbo.t_scenario_candidate
    (
        candidate_id       int IDENTITY(1,1) NOT NULL,
        source_url         nvarchar(800)  NOT NULL,
        source_kind        varchar(20)    NOT NULL,  /* catalog = 公開シナリオ集 / search = キーワード検索 */
        source_name        nvarchar(200)  NOT NULL,  /* 取得元の名前（例: アーキテクチャ センター / Microsoft Learn 検索） */
        title              nvarchar(400)  NOT NULL,
        category           nvarchar(300)  NULL,      /* 目次上の分類 */
        description        nvarchar(2000) NULL,
        published_date     date           NULL,      /* 出典ページの最終更新日（ms.date など） */
        search_keyword     nvarchar(200)  NULL,
        suggested_features varchar(400)   NULL,      /* 本文から推定した機能群（, 区切り） */
        status             varchar(20)    NOT NULL CONSTRAINT DF_t_cand_status DEFAULT 'new',  /* new / added / dismissed */
        found_at           datetime2(0)   NOT NULL CONSTRAINT DF_t_cand_found DEFAULT SYSDATETIME(),
        checked_at         datetime2(0)   NOT NULL CONSTRAINT DF_t_cand_checked DEFAULT SYSDATETIME(),
        CONSTRAINT PK_t_scenario_candidate PRIMARY KEY (candidate_id)
    );
    CREATE UNIQUE INDEX UX_t_scenario_candidate_url ON dbo.t_scenario_candidate (source_url);
END
GO

/* 利用者が候補から追加したシナリオ（seed の同期で消えないよう別表。出典 URL は必須） */
IF OBJECT_ID('dbo.u_scenario') IS NULL
BEGIN
    CREATE TABLE dbo.u_scenario
    (
        scenario_code  varchar(40)    NOT NULL,     /* U0001 など */
        candidate_id   int            NULL,
        category       nvarchar(60)   NOT NULL,
        name           nvarchar(120)  NOT NULL,
        summary        nvarchar(2000) NOT NULL,
        effect         nvarchar(1000) NULL,
        features       varchar(400)   NOT NULL,
        presets        varchar(400)   NULL,
        source_url     nvarchar(800)  NOT NULL,
        source_title   nvarchar(400)  NOT NULL,
        source_name    nvarchar(200)  NULL,
        source_date    date           NULL,
        created_at     datetime2(0)   NOT NULL CONSTRAINT DF_u_scenario_created DEFAULT SYSDATETIME(),
        CONSTRAINT PK_u_scenario PRIMARY KEY (scenario_code),
        CONSTRAINT FK_u_scenario_candidate FOREIGN KEY (candidate_id) REFERENCES dbo.t_scenario_candidate (candidate_id)
    );
END
GO

/* =====================================================================
   手順の内容更新（MS Learn の最新の公式手順で手順本文を更新する）
   ===================================================================== */

/* 手順ごとに「最後に確認した公式ページの内容」を覚えておき、次の取得で変わったかを判定する */
IF OBJECT_ID('dbo.t_step_review') IS NULL
BEGIN
    CREATE TABLE dbo.t_step_review
    (
        step_key      varchar(80)   NOT NULL,
        doc_key       nvarchar(400) NOT NULL,
        baseline_hash varchar(80)   NOT NULL,   /* 公式の手順・見出しのハッシュ */
        baseline_date date          NULL,       /* そのときの公式の最終更新日（ms.date） */
        reviewed_at   datetime2(0)  NOT NULL CONSTRAINT DF_t_step_review_at DEFAULT SYSDATETIME(),
        CONSTRAINT PK_t_step_review PRIMARY KEY (step_key)
    );
END
GO

/* 手順本文の更新履歴。is_active = 1 の行が手順書に使われる（無ければ seed の本文） */
IF OBJECT_ID('dbo.t_step_update') IS NULL
BEGIN
    CREATE TABLE dbo.t_step_update
    (
        update_id   int IDENTITY(1,1) NOT NULL,
        step_key    varchar(80)    NOT NULL,
        mode        varchar(20)    NOT NULL,   /* append = 公式手順を追記 / replace = 置き換え / manual = 手で編集 / import = JSON から */
        title       nvarchar(200)  NOT NULL,
        body        nvarchar(max)  NOT NULL,
        check_text  nvarchar(2000) NULL,
        doc_key     nvarchar(400)  NULL,
        doc_url     nvarchar(800)  NULL,
        doc_date    date           NULL,       /* 反映した公式ページの最終更新日 */
        note        nvarchar(400)  NULL,
        is_active   bit            NOT NULL CONSTRAINT DF_t_step_update_active DEFAULT 1,
        created_at  datetime2(0)   NOT NULL CONSTRAINT DF_t_step_update_created DEFAULT SYSDATETIME(),
        CONSTRAINT PK_t_step_update PRIMARY KEY (update_id)
    );
    CREATE INDEX IX_t_step_update_step ON dbo.t_step_update (step_key, is_active);
END
GO

PRINT N'PpBuildNaviDb のスキーマを確認・作成しました。';
GO
