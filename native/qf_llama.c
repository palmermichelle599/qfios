// llama.cpp 的 C 封装：只暴露几个「参数全是基本类型/指针」的函数，
// C# 侧就不用去匹配 llama_batch / llama_model_params 这些结构体布局。
#include <stddef.h>
#include <stdlib.h>
#include <string.h>
#include <stdio.h>

#include "llama.h"

typedef void (*qf_piece_cb)(const char* piece, void* ud);

typedef struct qf_ctx {
    struct llama_model*   model;
    const struct llama_vocab* vocab;
    struct llama_context* lctx;
    struct llama_sampler* smpl;
    int n_ctx;
} qf_ctx;

static void qf_log_cb(enum ggml_log_level level, const char* text, void* user_data) {
    (void)level; (void)text; (void)user_data;   // 手机端不刷日志
}

void* qf_load(const char* path, int n_ctx, int n_threads) {
    llama_log_set(qf_log_cb, NULL);
    llama_backend_init();

    struct llama_model_params mp = llama_model_default_params();
    mp.n_gpu_layers = 99;          // Metal 全量卸载

    struct llama_model* model = llama_model_load_from_file(path, mp);
    if (!model) return NULL;

    struct llama_context_params cp = llama_context_default_params();
    cp.n_ctx = (uint32_t)(n_ctx > 0 ? n_ctx : 2048);
    cp.n_batch = 512;
    cp.n_threads = (uint32_t)(n_threads > 0 ? n_threads : 4);
    cp.n_threads_batch = cp.n_threads;

    struct llama_context* lctx = llama_init_from_model(model, cp);
    if (!lctx) { llama_model_free(model); return NULL; }

    struct llama_sampler_chain_params sp = llama_sampler_chain_default_params();
    struct llama_sampler* smpl = llama_sampler_chain_init(sp);
    llama_sampler_chain_add(smpl, llama_sampler_init_top_k(40));
    llama_sampler_chain_add(smpl, llama_sampler_init_top_p(0.95f, 1));
    llama_sampler_chain_add(smpl, llama_sampler_init_temp(0.7f));
    llama_sampler_chain_add(smpl, llama_sampler_init_dist(LLAMA_DEFAULT_SEED));

    qf_ctx* c = (qf_ctx*)calloc(1, sizeof(qf_ctx));
    c->model = model;
    c->vocab = llama_model_get_vocab(model);
    c->lctx = lctx;
    c->smpl = smpl;
    c->n_ctx = cp.n_ctx;
    return c;
}

static int qf_tokenize(const struct llama_vocab* v, const char* text, llama_token* out, int cap) {
    return llama_tokenize(v, text, (int32_t)strlen(text), out, cap, 1, 0);
}

int qf_generate(void* handle, const char* prompt, int max_tokens,
                char* out, int out_cap, qf_piece_cb cb, void* ud) {
    qf_ctx* c = (qf_ctx*)handle;
    if (!c || !prompt || !out) return -1;

    llama_token* toks = (llama_token*)malloc(sizeof(llama_token) * c->n_ctx);
    int n = qf_tokenize(c->vocab, prompt, toks, c->n_ctx - 8);
    if (n <= 0) { free(toks); return -2; }

    int written = 0;
    int produced = 0;
    if (max_tokens <= 0) max_tokens = 256;

    for (int i = 0; i < max_tokens; i++) {
        if (n + 1 >= c->n_ctx) break;
        struct llama_batch batch = llama_batch_get_one(toks + (n - 1), 1);
        if (llama_decode(c->lctx, batch) != 0) break;

        llama_token id = llama_sampler_sample(c->smpl, c->lctx, -1);
        llama_sampler_accept(c->smpl, id);

        if (llama_vocab_is_eog(c->vocab, id)) break;

        char piece[256];
        int np = llama_token_to_piece(c->vocab, id, piece, (int)sizeof(piece), 0, 1);
        if (np > 0) {
            piece[np] = 0;
            if (cb) cb(piece, ud);
            if (written + np < out_cap) {
                memcpy(out + written, piece, (size_t)np);
                written += np;
                out[written] = 0;
            }
        }
        toks[n++] = id;
        produced++;
    }

    free(toks);
    return produced;
}

void qf_free(void* handle) {
    qf_ctx* c = (qf_ctx*)handle;
    if (!c) return;
    if (c->smpl) llama_sampler_free(c->smpl);
    if (c->lctx) llama_free(c->lctx);
    if (c->model) llama_model_free(c->model);
    free(c);
}

int qf_context_size(void* handle) {
    qf_ctx* c = (qf_ctx*)handle;
    return c ? c->n_ctx : 0;
}
