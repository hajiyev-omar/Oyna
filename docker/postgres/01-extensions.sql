-- Dev convenience only. The source of truth is the bootstrap migration in Api (CLAUDE.md);
-- IF NOT EXISTS keeps both paths compatible.
CREATE EXTENSION IF NOT EXISTS btree_gist;
CREATE EXTENSION IF NOT EXISTS postgis;
