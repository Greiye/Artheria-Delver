import sys, functools
from http.server import SimpleHTTPRequestHandler as S, ThreadingHTTPServer
class H(S):
    def end_headers(self):
        self.send_header("Cross-Origin-Opener-Policy","same-origin"); self.send_header("Cross-Origin-Embedder-Policy","require-corp"); super().end_headers()
    def log_message(self,*a): pass
ThreadingHTTPServer(("127.0.0.1",8123),functools.partial(H,directory=sys.argv[1])).serve_forever()
