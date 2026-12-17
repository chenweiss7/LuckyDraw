import json, uuid, time, sys, concurrent.futures
from urllib.request import Request, urlopen
from urllib.error import HTTPError, URLError

def call(path, cookie='', body=None, expect=200):
    req = Request('http://api:8080/api/'+path,
                  data=None if body is None else json.dumps(body).encode(),
                  headers={'Content-Type':'application/json','Cookie':cookie})
    try:
        response=urlopen(req,timeout=10)
    except HTTPError as err:
        response=err
    with response:
        data=response.read()
        assert response.status==expect,(path,response.status,data)
        return (json.loads(data) if data and expect==200 else None),response.headers

for _ in range(50):
    try:
        call('ready')
        break
    except (URLError, AssertionError, TimeoutError):
        time.sleep(1)
else:
    raise RuntimeError('API not ready')

def profile():
    return call('game/profile',body={})[1]['Set-Cookie'].split(';')[0]

a,b=profile(),profile()
assert a!=b
call('game/history',expect=401)
rid=str(uuid.uuid4())
def draw(n):
    return dict(roundId=rid,number=n)
call('game/play',a,draw(0),400)
with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
    results=list(pool.map(lambda _:call('game/play',a,draw(7))[0],range(12)))
assert all(item==results[0] for item in results)
result,headers=call('game/play',a,draw(7))
assert result==results[0]
assert headers['X-Round-Cache']==('BYPASS' if '--offline' in sys.argv else 'HIT'),headers
call('game/play',a,draw(2),409)
assert call('game/history',b)[0]==[]
other=call('game/play',b,draw(2))[0]
for cookie,n,r in [(a,7,result),(b,2,other)]:
    assert r['selectedNumber']==n
    assert call('game/history',cookie)[0]==[r]
    assert call('game/stats',cookie)[0]==dict(rounds=1,wins=int(r['isWinner']),points=r['points'])
print('PASS | 12 concurrent requests, retries, conflicts, profiles, totals | Redis:',headers['X-Round-Cache'])
