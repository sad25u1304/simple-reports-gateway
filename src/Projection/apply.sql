INSERT INTO projections(report_id,title,author,revision) VALUES ($report,$title,$author,$rev)
ON CONFLICT(report_id) DO UPDATE SET title=excluded.title, author=excluded.author, revision=excluded.revision
WHERE excluded.revision > projections.revision;
