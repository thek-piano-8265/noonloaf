globalThis.noonloaf = {
    address: () => location.origin + location.pathname,
    query: () => decodeURIComponent(location.search + location.hash)
};
