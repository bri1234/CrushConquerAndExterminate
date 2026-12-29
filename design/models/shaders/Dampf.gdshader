shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec3 tint : source_color = vec3(.96,.97,1.);
void vertex(){
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
}
void fragment(){
    float f = max(0.0,1.0-length(UV * 2.0-1.0));
    ALBEDO = tint;
    ALPHA = f*f*COLOR.a*.68;
}
