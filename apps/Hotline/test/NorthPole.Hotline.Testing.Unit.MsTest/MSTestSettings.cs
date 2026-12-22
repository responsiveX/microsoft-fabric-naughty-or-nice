// The unit tests are in-memory and share no state, so every test method can run in parallel.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]
