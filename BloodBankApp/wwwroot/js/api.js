const api = {
  async request(method, url, body) {
    let res;
    try {
      res = await fetch(url, {
        method,
        headers: body !== undefined ? { 'Content-Type': 'application/json' } : {},
        body: body !== undefined ? JSON.stringify(body) : undefined,
        credentials: 'same-origin'
      });
    } catch {
      throw new Error('Cannot reach the server. Is the application running?');
    }
    let data = null;
    try { data = await res.json(); } catch {  }
    if (!res.ok) {
      if (res.status === 401 && !url.includes('/auth/login') && typeof onSessionExpired === 'function') onSessionExpired();
      const err = new Error((data && data.error) || `Request failed (${res.status}).`);
      err.status = res.status;
      throw err;
    }
    return data;
  },
  get: (url) => api.request('GET', url),
  post: (url, body = {}) => api.request('POST', url, body),
  put: (url, body = {}) => api.request('PUT', url, body),
  del: (url) => api.request('DELETE', url)
};

function toQuery(obj = {}) {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(obj)) if (v !== '' && v != null) p.set(k, v);
  const s = p.toString();
  return s ? '?' + s : '';
}
