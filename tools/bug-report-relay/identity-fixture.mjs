import { RequestIdentityStore } from "./request-identities.mjs";

export function identityFixture() {
    const values = new Map();
    const storage = {
        get: async key => values.get(key), put: async (key, value) => { values.set(key, value); },
        transaction: async action => action(storage)
    };
    const object = new RequestIdentityStore({ storage });
    const namespace = { idFromName: name => name,
        get: () => ({ fetch: (url, init) => object.fetch(new Request(url, init)) }) };
    return { values, namespace, object };
}
