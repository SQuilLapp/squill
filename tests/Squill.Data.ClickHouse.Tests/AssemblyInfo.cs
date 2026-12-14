using Xunit;

// One container shared by the Docker tests, so classes run one at a time.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
