// The tests call real Azure resources. Run them one at a time so they don't compete for the
// serverless database while it resumes.
[assembly: DoNotParallelize]
