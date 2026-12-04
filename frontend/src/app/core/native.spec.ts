import { normaliseServerUrl } from './native';

describe('server address', () => {
  it('adds https when none is typed', () => {
    expect(normaliseServerUrl('farm.example.com')).toBe('https://farm.example.com');
  });

  it('keeps http and a port, and drops a path and trailing slash', () => {
    expect(normaliseServerUrl('http://192.168.0.5:5187/')).toBe('http://192.168.0.5:5187');
    expect(normaliseServerUrl('https://farm.example.com/app/login')).toBe('https://farm.example.com');
  });

  it('ignores spaces and capitals in the scheme', () => {
    expect(normaliseServerUrl('  HTTPS://Farm.Example.com  ')).toBe('https://farm.example.com');
  });

  it('refuses things that are not web addresses', () => {
    expect(normaliseServerUrl('')).toBeNull();
    expect(normaliseServerUrl('   ')).toBeNull();
    expect(normaliseServerUrl('ftp://farm.example.com')).toBeNull();
    expect(normaliseServerUrl('javascript://alert(1)')).toBeNull();
    expect(normaliseServerUrl('not a url')).toBeNull();
  });
});
